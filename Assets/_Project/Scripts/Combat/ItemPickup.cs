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
        private ushort shownId;

        public ItemStack Item => item.Value;
        public bool CanInteract => IsSpawned && !item.Value.IsEmpty;

        public string Prompt
        {
            get
            {
                ItemStack value = item.Value;
                ItemDefinition definition = value.Definition;
                string name = definition != null ? definition.DisplayName : "Item";
                return "[E] " + name + (value.Amount > 1 ? " x" + value.Amount : "") + " oppakken";
            }
        }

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
            if (current.Id != shownId)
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

            ItemStack value = item.Value;
            shownId = value.Id;
            ItemDefinition definition = value.Definition;
            GameObject model = definition != null ? (definition.Weapon != null && definition.Weapon.VisualPrefab != null ? definition.Weapon.VisualPrefab : definition.Model) : null;
            if (model != null)
            {
                GameObject instance = Instantiate(model, transform);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = definition.Weapon != null ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;
                foreach (Collider modelCollider in instance.GetComponentsInChildren<Collider>())
                {
                    Destroy(modelCollider);
                }

                visual = instance.transform;
            }
            else
            {
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(box.GetComponent<Collider>());
                box.transform.SetParent(transform, false);
                box.transform.localScale = new Vector3(0.2f, 0.12f, 0.15f);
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

            float lift = transform.position.y + 0.01f - bounds.min.y;
            visual.position += Vector3.up * lift;
            bounds.center += Vector3.up * lift;

            BoxCollider trigger = GetComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = transform.InverseTransformPoint(bounds.center);
            Vector3 size = transform.InverseTransformVector(bounds.size);
            trigger.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) + Vector3.one * 0.15f;
        }

        public void ServerInteract(PlayerInventory user)
        {
            if (!IsSpawned || user == null)
            {
                return;
            }

            ItemStack value = item.Value;
            int remaining = user.ServerAdd(value);
            if (remaining == value.Amount)
            {
                user.ServerMessage("Je inventory is vol.");
                return;
            }

            user.PickupFeedbackRpc(value.Id, value.Amount - remaining);
            if (remaining > 0)
            {
                item.Value = value.WithAmount(remaining);
                return;
            }

            NetworkObject.Despawn(true);
        }
    }
}
