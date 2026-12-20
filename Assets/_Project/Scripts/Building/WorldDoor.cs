using System.Collections.Generic;
using Sweep.Combat;
using Sweep.Core;
using Sweep.Items;
using Sweep.WorldGen;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Building
{
    /// <summary>
    /// Een deur in de wereld (POI-gebouwen) zonder eigenaar: iedereen kan hem met E openen en sluiten, en de stand
    /// is voor alle spelers gelijk. De server zet er één neer op elk deurpunt in een POI-stuk: een leeg object
    /// waarvan de naam begint met "DoorSpot__", gevolgd door het kit-stuk van het deurblad en de openingshoek
    /// (bijvoorbeeld "DoorSpot__schoolhouse_door_front__95"). Het deurblad zelf komt uit de POI-kit.
    /// </summary>
    public sealed class WorldDoor : NetworkBehaviour, IInteractable
    {
        public const string SpotPrefix = "DoorSpot__";

        private readonly NetworkVariable<FixedString64Bytes> style = new NetworkVariable<FixedString64Bytes>();
        private readonly NetworkVariable<float> openAngle = new NetworkVariable<float>(95f);
        private readonly NetworkVariable<bool> open = new NetworkVariable<bool>(false);

        private DoorLeaf leaf;

        // De server vult deze in vóór het spawnen; in OnNetworkSpawn gaan ze naar de NetworkVariables.
        private string pendingStyle;
        private float pendingAngle = 95f;

        public string Prompt => "[E] " + Loc.T(open.Value ? "Deur sluiten" : "Deur openen");

        public bool CanInteract => leaf != null;

        public override void OnNetworkSpawn()
        {
            if (IsServer && !string.IsNullOrEmpty(pendingStyle))
            {
                style.Value = pendingStyle;
                openAngle.Value = pendingAngle;
            }

            CreateLeaf();
            open.OnValueChanged += OnOpenChanged;
            if (leaf != null)
            {
                leaf.SetOpen(open.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            open.OnValueChanged -= OnOpenChanged;
        }

        private void OnOpenChanged(bool previous, bool current)
        {
            if (leaf != null)
            {
                leaf.SetOpen(current);
            }
        }

        public void ServerInteract(PlayerInventory user)
        {
            if (!IsServer)
            {
                return;
            }

            open.Value = !open.Value;
        }

        private void CreateLeaf()
        {
            if (leaf != null)
            {
                return;
            }

            SweepWorld world = SweepWorld.Instance;
            PoiKit kit = world != null && world.Settings != null ? world.Settings.PoiKit : null;
            PoiPiece piece = kit != null ? kit.Find(style.Value.ToString()) : null;
            if (piece == null || piece.Prefab == null)
            {
                Debug.LogWarning("[Sweep] Deurblad '" + style.Value + "' staat niet in de POI-kit.");
                return;
            }

            GameObject visual = Instantiate(piece.Prefab, transform, false);
            visual.name = "Leaf";
            leaf = visual.GetComponent<DoorLeaf>();
            if (leaf == null)
            {
                leaf = visual.AddComponent<DoorLeaf>();
            }

            leaf.Mode = DoorLeaf.Motion.Swing;
            leaf.OpenAngle = openAngle.Value;
        }

        /// <summary>Server: zet op elk deurpunt onder <paramref name="root"/> een wereld-deur neer.</summary>
        public static int ServerSpawnAll(GameObject prefab, Transform root)
        {
            if (prefab == null || root == null || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            {
                return 0;
            }

            int count = 0;
            foreach (Transform spot in FindSpots(root))
            {
                string[] parts = spot.name.Substring(SpotPrefix.Length).Split(new[] { "__" }, System.StringSplitOptions.None);
                if (parts.Length == 0 || string.IsNullOrEmpty(parts[0]))
                {
                    continue;
                }

                // Unity zet een punt in een FBX-naam soms om: alles na een spatie of punt hoort er niet bij.
                string pieceName = parts[0].Split(' ', '.')[0];
                float angle = 95f;
                if (parts.Length > 1)
                {
                    string number = parts[1].Split(' ', '.')[0].Replace('m', '-');
                    float.TryParse(number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out angle);
                }

                GameObject instance = Instantiate(prefab, spot.position, spot.rotation);
                WorldDoor door = instance.GetComponent<WorldDoor>();
                door.pendingStyle = pieceName;
                door.pendingAngle = angle;
                instance.GetComponent<NetworkObject>().Spawn(true);
                count++;
            }

            Debug.Log("[Sweep] " + count + " wereld-deuren geplaatst.");
            return count;
        }

        private static IEnumerable<Transform> FindSpots(Transform root)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name.StartsWith(SpotPrefix))
                {
                    yield return child;
                }
            }
        }
    }
}
