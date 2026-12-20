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
        private readonly NetworkVariable<bool> roll = new NetworkVariable<bool>(false);   // roldeur: rolt omhoog

        private DoorLeaf leaf;

        // De server vult deze in vóór het spawnen; in OnNetworkSpawn gaan ze naar de NetworkVariables.
        private string pendingStyle;
        private float pendingAngle = 95f;
        private bool pendingRoll;
        private bool pendingPair;

        // Server: dubbele deur (spotnaam eindigt op "__pair"): de andere helft gaat altijd mee open en dicht.
        private WorldDoor partner;

        public string Prompt => "[E] " + Loc.T(open.Value ? "Deur sluiten" : "Deur openen");

        public bool CanInteract => leaf != null;

        public string Style => style.Value.ToString();

        /// <summary>Het zichtbare blad (met collider), of null zolang het nog niet gemaakt is.</summary>
        public DoorLeaf Leaf => leaf;

        public void ServerSetOpen(bool value)
        {
            if (IsServer)
            {
                open.Value = value;
                if (partner != null && partner.open.Value != value)
                {
                    partner.open.Value = value;
                }
            }
        }

        /// <summary>Server: alle wereld-deuren, op vaste volgorde (positie), voor het testcommando 'deur'.</summary>
        public static List<WorldDoor> ServerAll()
        {
            List<WorldDoor> list = new List<WorldDoor>(FindObjectsByType<WorldDoor>(FindObjectsInactive.Exclude));
            list.Sort((a, b) =>
            {
                int c = a.transform.position.x.CompareTo(b.transform.position.x);
                return c != 0 ? c : a.transform.position.z.CompareTo(b.transform.position.z);
            });
            return list;
        }

        /// <summary>Een plek 1,8 m voor de deur aan de buitenkant (open lucht erboven), en de kijkrichting naar de deur.</summary>
        public bool TryGetOutsideSpot(out Vector3 stand, out float yaw)
        {
            stand = transform.position;
            yaw = 0f;
            BoxCollider box = GetComponentInChildren<BoxCollider>();
            if (box == null)
            {
                return false;
            }

            Vector3 worldCentre = box.transform.TransformPoint(box.center);
            Vector3 centre = new Vector3(worldCentre.x, transform.position.y, worldCentre.z);
            // de dunne as van het deurblad (lokaal, bij een dichte deur) = de richting door de deur heen
            Vector3 localThin = box.size.x < box.size.z ? Vector3.right : Vector3.forward;
            Vector3 through = transform.TransformDirection(localThin);
            through.y = 0f;
            through.Normalize();
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 candidate = centre + through * side * 1.8f + Vector3.up * 0.2f;
                bool roofed = Physics.Raycast(candidate + Vector3.up * 0.5f, Vector3.up, 30f, ~0, QueryTriggerInteraction.Ignore);
                if (!roofed)
                {
                    stand = candidate;
                    Vector3 look = centre - candidate;
                    yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
                    return true;
                }
            }

            return false;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && !string.IsNullOrEmpty(pendingStyle))
            {
                style.Value = pendingStyle;
                openAngle.Value = pendingAngle;
                roll.Value = pendingRoll;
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

            ServerSetOpen(!open.Value);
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
            SweepWorld.TintDoorLeaf(visual, transform.position);
            leaf = visual.GetComponent<DoorLeaf>();
            if (leaf == null)
            {
                leaf = visual.AddComponent<DoorLeaf>();
            }

            leaf.Mode = roll.Value ? DoorLeaf.Motion.Roll : DoorLeaf.Motion.Swing;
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
            List<WorldDoor> pairs = new List<WorldDoor>();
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
                bool isRoll = false;
                if (parts.Length > 1)
                {
                    string token = parts[1].Split(' ', '.')[0];
                    if (token == "roll")
                    {
                        isRoll = true;
                    }
                    else if (token.StartsWith("in") || token.StartsWith("out"))
                    {
                        // "in90" / "out95": de richting wordt hier bepaald (naar het midden van het gebouw toe of ervan af),
                        // zodat er geen tekenafspraak tussen Blender en Unity nodig is.
                        bool inward = token.StartsWith("in");
                        float.TryParse(token.Substring(inward ? 2 : 3), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float magnitude);
                        angle = ResolveSwing(spot, pieceName, magnitude, inward);
                    }
                    else
                    {
                        float.TryParse(token.Replace('m', '-'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out angle);
                    }
                }

                GameObject instance = Instantiate(prefab, spot.position, spot.rotation);
                WorldDoor door = instance.GetComponent<WorldDoor>();
                door.pendingStyle = pieceName;
                door.pendingAngle = angle;
                door.pendingRoll = isRoll;
                door.pendingPair = parts.Length > 2 && parts[2].Split(' ', '.')[0] == "pair";
                instance.GetComponent<NetworkObject>().Spawn(true);
                if (door.pendingPair)
                {
                    pairs.Add(door);
                }

                count++;
            }

            // Dubbele deuren koppelen: elke helft aan de dichtstbijzijnde andere helft (binnen 2 m).
            foreach (WorldDoor door in pairs)
            {
                if (door.partner != null)
                {
                    continue;
                }

                WorldDoor best = null;
                float bestDistance = 4f;
                foreach (WorldDoor other in pairs)
                {
                    float distance = (other.transform.position - door.transform.position).sqrMagnitude;
                    if (other != door && other.partner == null && distance < bestDistance)
                    {
                        best = other;
                        bestDistance = distance;
                    }
                }

                if (best != null)
                {
                    door.partner = best;
                    best.partner = door;
                }
            }

            Debug.Log("[Sweep] " + count + " wereld-deuren geplaatst.");
            return count;
        }

        /// <summary>Kiest het teken van de openingshoek zodat het blad naar binnen (of naar buiten) draait.</summary>
        private static float ResolveSwing(Transform spot, string leafPiece, float magnitude, bool inward)
        {
            SweepWorld world = SweepWorld.Instance;
            PoiPiece piece = world != null && world.Settings != null && world.Settings.PoiKit != null ? world.Settings.PoiKit.Find(leafPiece) : null;
            BoxCollider box = piece != null && piece.Prefab != null ? piece.Prefab.GetComponentInChildren<BoxCollider>() : null;

            // Midden van het gebouw: de renderers van het geplaatste stuk waar het deurpunt in zit.
            Transform building = spot;
            while (building.parent != null && (world == null || building.parent.parent != world.PoiRoot))
            {
                building = building.parent;
            }

            Bounds bounds = new Bounds(building.position, Vector3.zero);
            bool any = false;
            foreach (Renderer renderer in building.GetComponentsInChildren<Renderer>())
            {
                if (!any)
                {
                    bounds = renderer.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            Vector3 leafCentre = spot.position + spot.rotation * (box != null ? box.center : Vector3.right * 0.4f);
            Vector3 offset = leafCentre - spot.position;
            Vector3 plus = spot.position + Quaternion.AngleAxis(magnitude, spot.up) * offset;
            Vector3 minus = spot.position + Quaternion.AngleAxis(-magnitude, spot.up) * offset;
            Vector3 centre = bounds.center;
            float dPlus = new Vector2(plus.x - centre.x, plus.z - centre.z).sqrMagnitude;
            float dMinus = new Vector2(minus.x - centre.x, minus.z - centre.z).sqrMagnitude;
            bool plusIsInward = dPlus < dMinus;
            return (plusIsInward == inward) ? magnitude : -magnitude;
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
