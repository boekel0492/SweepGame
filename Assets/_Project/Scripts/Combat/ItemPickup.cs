using Sweep.Items;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ItemPickup : NetworkBehaviour, IInteractable
    {
        private readonly NetworkVariable<ItemStack> item = new NetworkVariable<ItemStack>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private Transform visual;
        private float despawnAt = float.MaxValue;
        private ItemStack pending;

        public ItemStack Item => item.Value;
        public bool CanInteract => IsSpawned;

        public string Prompt => "[E] " + item.Value.Describe() + " oppakken";

        public void ServerSetup(ItemStack value, float lifetime)
        {
            pending = value;
            despawnAt = lifetime > 0f ? Time.time + lifetime : float.MaxValue;
        }

        public override void OnNetworkSpawn()
        {
            int interactLayer = LayerMask.NameToLayer("Interact");
            if (interactLayer >= 0)
            {
                gameObject.layer = interactLayer;
            }

            if (IsServer)
            {
                item.Value = pending;
            }

            item.OnValueChanged += OnItemChanged;
            BuildVisual();
        }

        public override void OnNetworkDespawn()
        {
            item.OnValueChanged -= OnItemChanged;
        }

        private void OnItemChanged(ItemStack previous, ItemStack current)
        {
            if (previous.Id != current.Id)
            {
                BuildVisual();
            }
        }

        private void Update()
        {
            if (IsSpawned && IsServer && Time.time >= despawnAt)
            {
                NetworkObject.Despawn(true);
            }
        }

        private void BuildVisual()
        {
            if (visual != null)
            {
                Destroy(visual.gameObject);
            }

            ItemDefinition definition = item.Value.Definition;
            WeaponDefinition weapon = definition != null ? definition.Weapon : null;
            if (definition != null && definition.WorldPrefab != null)
            {
                GameObject instance = Instantiate(definition.WorldPrefab, transform);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                foreach (Collider extra in instance.GetComponentsInChildren<Collider>())
                {
                    Destroy(extra);
                }

                visual = instance.transform;
            }
            else if (weapon != null && weapon.VisualPrefab != null)
            {
                GameObject instance = Instantiate(weapon.VisualPrefab, transform);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                visual = instance.transform;
            }
            else
            {
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(box.GetComponent<Collider>());
                box.transform.SetParent(transform, false);
                box.transform.localScale = new Vector3(0.24f, 0.13f, 0.15f);
                WeaponDatabase database = WeaponDatabase.Instance;
                if (database != null && database.AmmoBoxMaterial != null)
                {
                    box.GetComponent<Renderer>().sharedMaterial = database.AmmoBoxMaterial;
                }

                visual = box.transform;
            }

            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                return;
            }

            Bounds bounds = renderers[0].bounds;
            foreach (Renderer itemRenderer in renderers)
            {
                bounds.Encapsulate(itemRenderer.bounds);
            }

            visual.position += Vector3.up * (transform.position.y + 0.01f - bounds.min.y);
            bounds.center += Vector3.up * (transform.position.y + 0.01f - bounds.min.y);

            BoxCollider trigger = GetComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = transform.InverseTransformPoint(bounds.center);
            Vector3 size = transform.InverseTransformVector(bounds.size);
            trigger.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) + Vector3.one * 0.15f;
        }

        public void ServerInteract(PlayerWeapons user)
        {
            if (!IsSpawned)
            {
                return;
            }

            ItemStack value = item.Value;
            if (user.Inventory == null || value.IsEmpty)
            {
                return;
            }

            ItemStack left = user.Inventory.ServerAdd(value);
            if (left.Amount == value.Amount)
            {
                user.InventoryFullRpc();
                return;
            }

            user.PickupFeedbackRpc();
            if (!left.IsEmpty)
            {
                item.Value = left;
                return;
            }

            if (WorldLoot.Instance != null)
            {
                WorldLoot.Instance.OnPickupTaken(this);
            }

            NetworkObject.Despawn(true);
        }
    }
}
