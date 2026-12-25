using System.Collections.Generic;
using Sweep.Items;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class WorldLoot : MonoBehaviour
    {
        private const float DroppedLifetime = 600f;

        [SerializeField] private GameObject pickupPrefab;
        [SerializeField] private GameObject corpsePrefab;
        [SerializeField] private GameObject cratePrefab;

        private readonly List<LootSpawnPoint> points = new List<LootSpawnPoint>();
        private bool running;

        public static WorldLoot Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            points.AddRange(GetComponentsInChildren<LootSpawnPoint>());
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void AddPoints(IEnumerable<LootSpawnPoint> added)
        {
            foreach (LootSpawnPoint point in added)
            {
                if (point != null && !points.Contains(point))
                {
                    points.Add(point);
                }
            }
        }

        public void ServerStart()
        {
            running = true;
            foreach (LootSpawnPoint point in points)
            {
                point.RespawnAt = 0f;
            }
        }

        private void Update()
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (!running || manager == null || !manager.IsServer)
            {
                return;
            }

            bool synced = false;
            foreach (LootSpawnPoint point in points)
            {
                if (point.Current != null && point.Current.IsSpawned)
                {
                    continue;
                }

                if (point.Current != null)
                {
                    point.Current = null;
                    point.RespawnAt = Time.time + point.RespawnSeconds;
                    continue;
                }

                if (Time.time < point.RespawnAt)
                {
                    continue;
                }

                // Pas spawnen als er echt een oppervlak onder het punt ligt (vloer, terrein, plank);
                // anders over een paar seconden opnieuw proberen: loot zweeft nooit.
                if (!synced)
                {
                    Physics.SyncTransforms();
                    synced = true;
                }

                if (!TrySurface(point.transform.position, out Vector3 surface))
                {
                    point.RespawnAt = Time.time + 5f;
                    continue;
                }

                point.RespawnAt = float.MaxValue;
                if (point.Crate)
                {
                    point.Current = SpawnCrate(point, surface);
                }
                else
                {
                    ItemStack stack = point.CreateItem();
                    ItemPickup pickup = stack.IsEmpty ? null : Spawn(stack, surface, point.transform.rotation, 0f);
                    point.Current = pickup != null ? pickup.NetworkObject : null;
                    if (point.Current == null)
                    {
                        point.RespawnAt = Time.time + point.RespawnSeconds;
                    }
                }
            }
        }

        public ItemPickup SpawnDropped(ItemStack stack, Vector3 position, Quaternion rotation)
        {
            return Spawn(stack, Ground(position), Quaternion.Euler(0f, rotation.eulerAngles.y + 90f, 0f), DroppedLifetime);
        }

        public void SpawnCorpse(Vector3 position, Quaternion rotation, string ownerName, List<ItemStack> items, bool uniform = false)
        {
            if (corpsePrefab == null)
            {
                foreach (ItemStack item in items)
                {
                    SpawnDropped(item, position + Random.insideUnitSphere * 0.5f + Vector3.up, rotation);
                }

                return;
            }

            GameObject instance = Instantiate(corpsePrefab, Ground(position + Vector3.up), Quaternion.Euler(0f, rotation.eulerAngles.y, 0f));
            instance.GetComponent<Corpse>().ServerSetup(ownerName, items, uniform);
            instance.GetComponent<NetworkObject>().Spawn(true);
        }

        private NetworkObject SpawnCrate(LootSpawnPoint point, Vector3 surface)
        {
            if (cratePrefab == null)
            {
                return null;
            }

            GameObject instance = Instantiate(cratePrefab, surface, point.transform.rotation);
            instance.GetComponent<ItemContainer>().ServerSetup(point.Table != null && !string.IsNullOrEmpty(point.Table.DisplayName) ? point.Table.DisplayName : "Houten kist", point.CreateCrateContents(), 12);
            NetworkObject networkObject = instance.GetComponent<NetworkObject>();
            networkObject.Spawn(true);
            return networkObject;
        }

        private ItemPickup Spawn(ItemStack stack, Vector3 position, Quaternion rotation, float lifetime)
        {
            if (pickupPrefab == null || stack.IsEmpty)
            {
                return null;
            }

            GameObject instance = Instantiate(pickupPrefab, position, rotation);
            ItemPickup pickup = instance.GetComponent<ItemPickup>();
            pickup.ServerSetup(stack, lifetime);
            instance.GetComponent<NetworkObject>().Spawn(true);
            return pickup;
        }

        private static Vector3 Ground(Vector3 position)
        {
            return TrySurface(position, out Vector3 surface) ? surface : position;
        }

        private const float ClearRadius = 0.14f;

        private static readonly Vector3[] Nudges =
        {
            Vector3.zero,
            new Vector3(0.35f, 0f, 0f), new Vector3(-0.35f, 0f, 0f), new Vector3(0f, 0f, 0.35f), new Vector3(0f, 0f, -0.35f),
            new Vector3(0.6f, 0f, 0.6f), new Vector3(-0.6f, 0f, 0.6f), new Vector3(0.6f, 0f, -0.6f), new Vector3(-0.6f, 0f, -0.6f)
        };

        /// <summary>
        /// Zoekt het oppervlak waar loot op hoort te liggen. Eerst omhoog kijken naar een plafond, zodat de
        /// straal binnen de kamer begint (nooit vanaf het dak en nooit van onder de vloer); dan omlaag naar
        /// vloer, plank of terrein. Ligt er geen oppervlak, of zit de plek in een muur, dan een stukje opzij.
        /// </summary>
        public static bool TrySurface(Vector3 spot, out Vector3 surface)
        {
            int mask = ServerBallistics.WorldMask;
            foreach (Vector3 nudge in Nudges)
            {
                Vector3 origin = spot + nudge;
                float top = 3f;
                if (Physics.Raycast(origin, Vector3.up, out RaycastHit ceiling, 3f, mask, QueryTriggerInteraction.Ignore))
                {
                    top = Mathf.Max(0.05f, ceiling.distance - 0.05f);
                }

                Vector3 start = origin + Vector3.up * top;
                if (!Physics.Raycast(start, Vector3.down, out RaycastHit hit, top + 6f, mask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.6f)
                {
                    continue;
                }

                // Niet in een muur of kast: rond het voorwerp moet ruimte zijn.
                if (Physics.CheckSphere(hit.point + Vector3.up * (ClearRadius + 0.04f), ClearRadius, mask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                surface = hit.point;
                return true;
            }

            surface = spot;
            return false;
        }
    }
}
