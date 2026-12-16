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
        private const float DroppedLifetime = 300f;

        [SerializeField] private GameObject pickupPrefab;
        [SerializeField] private GameObject corpsePrefab;

        private readonly List<LootSpawnPoint> points = new List<LootSpawnPoint>();
        private bool running;

        public static WorldLoot Instance { get; private set; }

        public GameObject PickupPrefab => pickupPrefab;
        public GameObject CorpsePrefab => corpsePrefab;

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

                point.Current = null;
                if (Time.time >= point.RespawnAt)
                {
                    ItemStack stack = point.CreateItem();
                    point.Current = stack.IsEmpty ? null : Spawn(stack, Ground(point.transform.position + Vector3.up), point.transform.rotation, 0f);
                    point.RespawnAt = float.MaxValue;
                }
            }
        }

        public void OnPickupTaken(ItemPickup pickup)
        {
            foreach (LootSpawnPoint point in points)
            {
                if (point.Current == pickup)
                {
                    point.Current = null;
                    point.RespawnAt = Time.time + point.RespawnSeconds;
                }
            }
        }

        public ItemPickup SpawnDropped(ItemStack item, Vector3 position, Quaternion rotation)
        {
            return Spawn(item, Ground(position), Quaternion.Euler(0f, rotation.eulerAngles.y + 90f, 0f), DroppedLifetime);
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
            Corpse corpse = instance.GetComponent<Corpse>();
            corpse.ServerSetup(ownerName, items);
            instance.GetComponent<NetworkObject>().Spawn(true);
        }

        private ItemPickup Spawn(ItemStack item, Vector3 position, Quaternion rotation, float lifetime)
        {
            if (pickupPrefab == null)
            {
                return null;
            }

            GameObject instance = Instantiate(pickupPrefab, position, rotation);
            ItemPickup pickup = instance.GetComponent<ItemPickup>();
            pickup.ServerSetup(item, lifetime);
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
