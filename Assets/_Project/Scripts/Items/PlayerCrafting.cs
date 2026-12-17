using System;
using Sweep.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Items
{
    [Serializable]
    public struct CraftJob : INetworkSerializable, IEquatable<CraftJob>
    {
        public ushort Recipe;
        public byte Count;
        public double End;
        public float Duration;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Recipe);
            serializer.SerializeValue(ref Count);
            serializer.SerializeValue(ref End);
            serializer.SerializeValue(ref Duration);
        }

        public bool Equals(CraftJob other)
        {
            return Recipe == other.Recipe && Count == other.Count && End.Equals(other.End) && Duration.Equals(other.Duration);
        }

        public override bool Equals(object obj)
        {
            return obj is CraftJob other && Equals(other);
        }

        public override int GetHashCode()
        {
            return Recipe | (Count << 16);
        }
    }

    [RequireComponent(typeof(PlayerInventory))]
    public sealed class PlayerCrafting : NetworkBehaviour
    {
        public const int MaxJobs = 8;
        public const int MaxCount = 20;

        private NetworkList<CraftJob> queue;
        private PlayerInventory inventory;
        private PlayerHealth health;

        public NetworkList<CraftJob> Queue => queue;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            health = GetComponent<PlayerHealth>();
            queue = new NetworkList<CraftJob>(null, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);
        }

        public static bool HasTool(PlayerInventory inventory, Recipe recipe)
        {
            return recipe.Tool == null || inventory.CountItem(recipe.Tool.Id) > 0;
        }

        public static int MaxCraftable(PlayerInventory inventory, Recipe recipe)
        {
            if (recipe == null || recipe.Result == null || !HasTool(inventory, recipe))
            {
                return 0;
            }

            int max = MaxCount;
            foreach (Ingredient ingredient in recipe.Ingredients)
            {
                if (ingredient.Item == null || ingredient.Amount <= 0)
                {
                    continue;
                }

                max = Mathf.Min(max, inventory.CountItem(ingredient.Item.Id) / ingredient.Amount);
            }

            return max;
        }

        public void RequestCraft(int recipe, int count)
        {
            CraftRpc((ushort)recipe, (byte)Mathf.Clamp(count, 1, MaxCount));
        }

        public void RequestCancel(int index)
        {
            CancelRpc((byte)index);
        }

        [Rpc(SendTo.Server)]
        private void CraftRpc(ushort recipeIndex, byte count, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || (health != null && health.IsDead) || queue.Count >= MaxJobs)
            {
                return;
            }

            Recipe recipe = ItemDatabase.GetRecipe(recipeIndex);
            int amount = Mathf.Clamp(count, 1, MaxCount);
            if (recipe == null || MaxCraftable(inventory, recipe) < amount)
            {
                inventory.ServerMessage("Niet genoeg materiaal.");
                return;
            }

            foreach (Ingredient ingredient in recipe.Ingredients)
            {
                if (ingredient.Item != null && ingredient.Amount > 0)
                {
                    inventory.ServerRemove(ingredient.Item.Id, ingredient.Amount * amount);
                }
            }

            double now = NetworkManager.ServerTime.Time;
            queue.Add(new CraftJob
            {
                Recipe = recipeIndex,
                Count = (byte)amount,
                Duration = Mathf.Max(0.5f, recipe.CraftTime),
                End = queue.Count == 0 ? now + Mathf.Max(0.5f, recipe.CraftTime) : 0d
            });
        }

        [Rpc(SendTo.Server)]
        private void CancelRpc(byte index, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || index >= queue.Count)
            {
                return;
            }

            CraftJob job = queue[index];
            Recipe recipe = ItemDatabase.GetRecipe(job.Recipe);
            queue.RemoveAt(index);
            if (recipe != null)
            {
                foreach (Ingredient ingredient in recipe.Ingredients)
                {
                    if (ingredient.Item != null && ingredient.Amount > 0)
                    {
                        Refund(ingredient.Item, ingredient.Amount * job.Count);
                    }
                }
            }

            StartHead();
        }

        private void Refund(ItemDefinition item, int amount)
        {
            while (amount > 0)
            {
                int part = Mathf.Min(amount, Mathf.Max(1, item.MaxStack));
                inventory.ServerAddOrDrop(item.Create(part));
                amount -= part;
            }
        }

        private void StartHead()
        {
            if (queue.Count == 0)
            {
                return;
            }

            CraftJob head = queue[0];
            if (head.End <= 0d)
            {
                head.End = NetworkManager.ServerTime.Time + head.Duration;
                queue[0] = head;
            }
        }

        public void ServerClear()
        {
            if (IsServer)
            {
                queue.Clear();
            }
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || queue.Count == 0)
            {
                return;
            }

            CraftJob head = queue[0];
            if (head.End <= 0d)
            {
                StartHead();
                return;
            }

            if (NetworkManager.ServerTime.Time < head.End)
            {
                return;
            }

            Recipe recipe = ItemDatabase.GetRecipe(head.Recipe);
            if (recipe != null && recipe.Result != null)
            {
                Refund(recipe.Result, Mathf.Max(1, recipe.Amount));
            }

            head.Count--;
            if (head.Count == 0)
            {
                queue.RemoveAt(0);
                StartHead();
            }
            else
            {
                head.End = NetworkManager.ServerTime.Time + head.Duration;
                queue[0] = head;
            }
        }
    }
}
