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

                point.RespawnAt = float.MaxValue;
                if (point.Crate)
                {
                    point.Current = SpawnCrate(point);
                }
                else
                {
                    ItemStack stack = point.CreateItem();
                    ItemPickup pickup = stack.IsEmpty ? null : Spawn(stack, Ground(point.transform.position + Vector3.up), point.transform.rotation, 0f);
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

        public void SpawnCorpse(Vector3 position, Quaternion rotation, string ownerName, List<ItemStack> items)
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
            instance.GetComponent<Corpse>().ServerSetup(ownerName, items);
            instance.GetComponent<NetworkObject>().Spawn(true);
        }

        private NetworkObject SpawnCrate(LootSpawnPoint point)
        {
            if (cratePrefab == null)
            {
                return null;
            }

            GameObject instance = Instantiate(cratePrefab, Ground(point.transform.position + Vector3.up), point.transform.rotation);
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
            if (Physics.Raycast(position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 20f, ServerBallistics.WorldMask, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }

            return position;
        }
    }
}
