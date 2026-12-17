using Sweep.Items;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
    [RequireComponent(typeof(ItemContainer))]
    public sealed class LootCrate : NetworkBehaviour
    {
        private const float EmptyDelay = 20f;

        private ItemContainer container;
        private float emptySince = -1f;

        private void Awake()
        {
            container = GetComponent<ItemContainer>();
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }

            if (!container.IsEmptyContainer)
            {
                emptySince = -1f;
                return;
            }

            if (emptySince < 0f)
            {
                emptySince = Time.time;
            }
            else if (Time.time - emptySince >= EmptyDelay)
            {
                NetworkObject.Despawn(true);
            }
        }
    }
}
