using System;
using System.Collections.Generic;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.Items
{
    public struct WearIds : INetworkSerializeByMemcpy, IEquatable<WearIds>
    {
        public ushort Head;
        public ushort Torso;
        public ushort Hands;
        public ushort Legs;
        public ushort Feet;
        public ushort Back;

        public ushort this[int index]
        {
            get
            {
                switch (index)
                {
                    case 0: return Head;
                    case 1: return Torso;
                    case 2: return Hands;
                    case 3: return Legs;
                    case 4: return Feet;
                    default: return Back;
                }
            }
            set
            {
                switch (index)
                {
                    case 0: Head = value; break;
                    case 1: Torso = value; break;
                    case 2: Hands = value; break;
                    case 3: Legs = value; break;
                    case 4: Feet = value; break;
                    default: Back = value; break;
                }
            }
        }

        public bool Equals(WearIds other)
        {
            return Head == other.Head && Torso == other.Torso && Hands == other.Hands && Legs == other.Legs && Feet == other.Feet && Back == other.Back;
        }
    }

    [RequireComponent(typeof(PlayerInventory))]
    public sealed class PlayerAppearance : NetworkBehaviour
    {
        private readonly NetworkVariable<WearIds> wear = new NetworkVariable<WearIds>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly List<GameObject> visuals = new List<GameObject>();
        private PlayerInventory inventory;

        public WearIds Wear => wear.Value;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                inventory.ServerChanged += ServerSync;
                ServerSync();
            }

            wear.OnValueChanged += OnWearChanged;
            Apply();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                inventory.ServerChanged -= ServerSync;
            }

            wear.OnValueChanged -= OnWearChanged;
            WearVisuals.Clear(visuals);
        }

        /// <summary>Draagt deze speler een volledig uniform?</summary>
        public bool WearsUniform
        {
            get
            {
                WearIds ids = wear.Value;
                for (int i = 0; i < PlayerInventory.WearSize; i++)
                {
                    ItemDefinition item = ItemDatabase.Get(ids[i]);
                    if (item != null && item.FullOutfit)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private void ServerSync()
        {
            WearIds ids = default;
            for (int i = 0; i < PlayerInventory.WearSize; i++)
            {
                ids[i] = inventory.GetSlot(PlayerInventory.WearStart + i).Id;
            }

            if (!ids.Equals(wear.Value))
            {
                wear.Value = ids;
            }
        }

        private void OnWearChanged(WearIds previous, WearIds current)
        {
            Apply();
        }

        private void Apply()
        {
            WearVisuals.Clear(visuals);
            PlayerController controller = GetComponent<PlayerController>();
            Transform bodyRoot = controller != null ? controller.BodyRoot : null;
            Animator animator = bodyRoot != null ? bodyRoot.GetComponentInChildren<Animator>(true) : null;
            if (animator == null)
            {
                return;
            }

            ShadowCastingMode shadows = ShadowCastingMode.On;
            SkinnedMeshRenderer skin = animator.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (skin != null)
            {
                shadows = skin.shadowCastingMode;
            }

            if (IsOwner)
            {
                shadows = ShadowCastingMode.ShadowsOnly;
            }

            OutfitSwitch outfit = animator.GetComponent<OutfitSwitch>();
            if (outfit != null)
            {
                outfit.Set(WearsUniform);
            }

            WearIds ids = wear.Value;
            for (int i = 0; i < PlayerInventory.WearSize; i++)
            {
                GameObject visual = WearVisuals.Attach(animator, ItemDatabase.Get(ids[i]), shadows);
                if (visual != null)
                {
                    visuals.Add(visual);
                }
            }
        }
    }
}
