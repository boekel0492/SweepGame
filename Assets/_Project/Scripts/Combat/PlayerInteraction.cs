using Sweep.Items;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sweep.Combat
{
    [RequireComponent(typeof(PlayerWeapons))]
    public sealed class PlayerInteraction : NetworkBehaviour
    {
        private const float Range = 2.5f;
        private const float ServerTolerance = 1.5f;

        private PlayerController controller;
        private PlayerWeapons weapons;
        private int mask;

        public IInteractable Current { get; private set; }

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            weapons = GetComponent<PlayerWeapons>();
            mask = ~0;
            foreach (string layer in new[] { "Player", "Viewmodel", "Ignore Raycast" })
            {
                int index = LayerMask.NameToLayer(layer);
                if (index >= 0)
                {
                    mask &= ~(1 << index);
                }
            }
        }

        private void Update()
        {
            if (!IsSpawned || !IsOwner)
            {
                return;
            }

            Current = null;
            if (controller.InputBlocked || weapons.Health.IsDead || controller.Look.PlayerCamera == null)
            {
                return;
            }

            Transform view = controller.Look.PlayerCamera.transform;
            if (Physics.Raycast(view.position, view.forward, out RaycastHit hit, Range, mask, QueryTriggerInteraction.Collide))
            {
                IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
                if (interactable != null && interactable.CanInteract)
                {
                    Current = interactable;
                }
            }

            Keyboard keyboard = Keyboard.current;
            if (Current != null && keyboard != null && keyboard[Keybinds.Get("Interact", Key.E)].wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked)
            {
                NetworkBehaviour behaviour = Current as NetworkBehaviour;
                if (behaviour != null && behaviour.IsSpawned)
                {
                    InteractRpc(new NetworkObjectReference(behaviour.NetworkObject));
                }
            }
        }

        [Rpc(SendTo.Server)]
        private void InteractRpc(NetworkObjectReference target, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapons.Health.IsDead)
            {
                return;
            }

            if (!target.TryGet(out NetworkObject networkObject))
            {
                return;
            }

            IInteractable interactable = networkObject.GetComponent<IInteractable>();
            if (interactable == null || !interactable.CanInteract)
            {
                return;
            }

            Vector3 eye = controller.ServerEyePosition;
            Collider targetCollider = networkObject.GetComponentInChildren<Collider>();
            Vector3 closest = targetCollider != null ? targetCollider.ClosestPoint(eye) : networkObject.transform.position;
            if (Vector3.Distance(eye, closest) > Range + ServerTolerance)
            {
                return;
            }

            interactable.ServerInteract(GetComponent<PlayerInventory>());
        }
    }
}
