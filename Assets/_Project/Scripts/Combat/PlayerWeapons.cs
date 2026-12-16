using System.Collections.Generic;
using Sweep.Items;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sweep.Combat
{
    [RequireComponent(typeof(PlayerController))]
    [RequireComponent(typeof(PlayerHealth))]
    public sealed class PlayerWeapons : NetworkBehaviour
    {
        private const float OriginTolerance = 2.5f;
        private const float AngleTolerance = 25f;
        private const float MaxRewind = 0.35f;
        private const float InterpolationDelay = 0.1f;

        [SerializeField] private ViewmodelWeapon viewmodel;
        [SerializeField] private BodyWeapon bodyWeapon;
        [SerializeField] private AudioSource audioSource;

        private readonly NetworkVariable<WeaponLoadout> loadout = new NetworkVariable<WeaponLoadout>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private PlayerController controller;
        private PlayerHealth health;
        private PlayerInventory inventory;
        private uint shotSequence;
        private float nextFireTime;
        private float localReloadEnd;
        private float aimBlend;
        private float fireCredits = 2f;
        private float serverReloadEnd;
        private bool serverReloadTactical;
        private int lastEquipKey = -1;

        public WeaponLoadout Loadout => loadout.Value;
        public WeaponDefinition ActiveWeapon => WeaponDatabase.Get(loadout.Value.ActiveId);
        public bool IsAiming { get; private set; }
        public float AimBlend => aimBlend;
        public bool IsReloading => loadout.Value.Reloading || Time.time < localReloadEnd;
        public float LastHitTime { get; private set; } = -10f;
        public bool LastHitKill { get; private set; }
        public PlayerController Controller => controller;
        public PlayerHealth Health => health;
        public PlayerInventory Inventory => inventory;

        public int DisplayedMagazine
        {
            get
            {
                WeaponLoadout current = loadout.Value;
                int pending = IsOwner ? (int)(shotSequence - current.LastShot) : 0;
                return Mathf.Max(0, current.GetMagazine(current.ActiveSlot) - Mathf.Max(0, pending));
            }
        }

        public int ReserveAmmo
        {
            get
            {
                WeaponDefinition weapon = ActiveWeapon;
                return weapon != null && inventory != null ? inventory.CountAmmo(weapon.Ammo) : 0;
            }
        }

        public string DisplayName
        {
            get
            {
                PlayerIdentity identity = GetComponent<PlayerIdentity>();
                return identity != null && !string.IsNullOrEmpty(identity.DisplayName) ? identity.DisplayName : "Speler";
            }
        }

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            health = GetComponent<PlayerHealth>();
            inventory = GetComponent<PlayerInventory>();
        }

        public override void OnNetworkSpawn()
        {
            if (audioSource != null)
            {
                audioSource.spatialBlend = IsOwner ? 0f : 1f;
                audioSource.minDistance = 3f;
                audioSource.maxDistance = 250f;
                audioSource.rolloffMode = AudioRolloffMode.Logarithmic;
            }

            if (IsOwner)
            {
                shotSequence = loadout.Value.LastShot;
                if (viewmodel != null)
                {
                    viewmodel.PlaySound = PlayLocal;
                }
            }
        }

        private void Update()
        {
            if (!IsSpawned)
            {
                return;
            }

            if (IsServer)
            {
                ServerTick();
            }

            if (IsOwner)
            {
                OwnerTick();
            }

            UpdateVisuals();
        }

        private void OwnerTick()
        {
            WeaponDefinition weapon = ActiveWeapon;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool blocked = controller.InputBlocked || health.IsDead || Cursor.lockState != CursorLockMode.Locked || keyboard == null || mouse == null;

            // Ander wapen in je hand: lokaal herladen afbreken.
            int equipKey = loadout.Value.PrimaryId * 256 + loadout.Value.Hotbar;
            if (equipKey != lastEquipKey)
            {
                lastEquipKey = equipKey;
                localReloadEnd = 0f;
            }

            // Wapen kiezen (1-6) en laten vallen (G) zit nu in PlayerInventory.
            bool sprinting = controller.Motor.IsSprinting;
            if (!blocked && keyboard.rKey.wasPressedThisFrame)
            {
                // R tijdens het herladen = afbreken (zoals in Rust). Je verliest niks.
                if (IsReloading)
                {
                    CancelReload();
                }
                else
                {
                    TryReload(weapon);
                }
            }
            else if (IsReloading && sprinting && !health.IsDead)
            {
                CancelReload();
            }

            IsAiming = !blocked && weapon != null && mouse.rightButton.isPressed && !IsReloading && !sprinting;
            aimBlend = Mathf.MoveTowards(aimBlend, IsAiming ? 1f : 0f, Time.deltaTime * 6f);

            if (blocked || weapon == null || IsReloading || sprinting)
            {
                return;
            }

            bool pressed = mouse.leftButton.wasPressedThisFrame;
            bool wantsFire = weapon.Mode == FireMode.Automatic ? mouse.leftButton.isPressed : pressed;
            if (!wantsFire || Time.time < nextFireTime)
            {
                return;
            }

            if (DisplayedMagazine > 0)
            {
                Fire(weapon);
            }
            else if (pressed)
            {
                nextFireTime = Time.time + 0.25f;
                PlayLocal(weapon.DrySound, 0.8f);
            }
        }

        private void TryReload(WeaponDefinition weapon)
        {
            int loaded = DisplayedMagazine;
            if (weapon == null || IsReloading || loaded >= weapon.MaxLoaded(loaded) || ReserveAmmo <= 0)
            {
                return;
            }

            float duration = weapon.ReloadDuration(loaded);
            localReloadEnd = Time.time + duration;
            if (viewmodel != null)
            {
                int rounds = Mathf.Min(ReserveAmmo, weapon.MagazineSize - loaded);
                viewmodel.StartReload(duration, loaded == 0, rounds);
            }

            PlayLocal(weapon.ReloadSound, 1f);
            ReloadRpc();
        }

        private void CancelReload()
        {
            localReloadEnd = 0f;
            if (viewmodel != null)
            {
                viewmodel.CancelReload();
            }

            CancelReloadRpc();
        }

        [Rpc(SendTo.Server)]
        private void CancelReloadRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId)
            {
                return;
            }

            WeaponLoadout current = loadout.Value;
            if (!current.Reloading)
            {
                return;
            }

            // Kogels gaan pas aan het eind in het magazijn, dus afbreken kost niks.
            current.Reloading = false;
            loadout.Value = current;
        }

        private void Fire(WeaponDefinition weapon)
        {
            nextFireTime = Time.time + weapon.FireInterval;
            Camera playerCamera = controller.Look.PlayerCamera;
            Transform view = playerCamera.transform;

            float speed = controller.Motor.HorizontalVelocity.magnitude;
            float moveFactor = Mathf.Clamp01(speed / Mathf.Max(0.1f, controller.Motor.Settings.WalkSpeed));
            float spread = Mathf.Lerp(weapon.HipSpread, weapon.AimSpread, aimBlend) + weapon.MoveSpreadBonus * moveFactor;
            if (!controller.Motor.IsGrounded)
            {
                spread += weapon.MoveSpreadBonus * 2f;
            }

            Vector3 direction = ApplySpread(view.forward, spread);
            Vector3 origin = view.position;

            shotSequence++;
            FireRpc(shotSequence, origin, direction);

            float recoilScale = Mathf.Lerp(1f, 0.6f, aimBlend);
            controller.Look.AddRecoil(weapon.RecoilPitch * recoilScale, Random.Range(-weapon.RecoilYaw, weapon.RecoilYaw) * recoilScale);
            if (viewmodel != null)
            {
                viewmodel.Kick(weapon);
            }

            PlayLocal(weapon.FireSound, 1f);
            if (weapon.Mode == FireMode.BoltAction)
            {
                PlayLocalDelayed(weapon.CycleSound, 0.35f);
            }

            Vector3 visualStart = origin + view.right * 0.08f - view.up * 0.06f + direction * 0.6f;
            CombatEffects.SpawnTracer(visualStart, direction * weapon.MuzzleVelocity, weapon.Drag, weapon.MaxLifetime);
        }

        private static Vector3 ApplySpread(Vector3 forward, float degrees)
        {
            if (degrees <= 0f)
            {
                return forward;
            }

            Vector2 random = Random.insideUnitCircle * Mathf.Tan(degrees * Mathf.Deg2Rad);
            Quaternion frame = Quaternion.LookRotation(forward);
            return (frame * new Vector3(random.x, random.y, 1f)).normalized;
        }

        private void PlayLocal(AudioClip clip, float volume)
        {
            if (clip != null && audioSource != null)
            {
                audioSource.PlayOneShot(clip, volume);
            }
        }

        private void PlayLocalDelayed(AudioClip clip, float delay)
        {
            if (clip != null && audioSource != null)
            {
                StartCoroutine(PlayAfter(clip, delay));
            }
        }

        private System.Collections.IEnumerator PlayAfter(AudioClip clip, float delay)
        {
            yield return new WaitForSeconds(delay);
            PlayLocal(clip, 0.9f);
        }

        private void UpdateVisuals()
        {
            WeaponDefinition weapon = health.IsDead ? null : ActiveWeapon;
            if (IsOwner)
            {
                controller.Look.SetAim(aimBlend, weapon != null ? weapon.AimHorizontalFov : 70f);
                if (viewmodel != null)
                {
                    viewmodel.SetWeapon(weapon);
                    viewmodel.Tick(aimBlend, IsReloading, Time.deltaTime);
                }
            }

            if (bodyWeapon != null)
            {
                bodyWeapon.SetWeapon(weapon);
                bodyWeapon.Tick(controller.LookPitch, controller.Motor.CrouchBlend);
            }
        }

        [Rpc(SendTo.Server)]
        private void FireRpc(uint sequence, Vector3 origin, Vector3 direction, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId)
            {
                return;
            }

            WeaponLoadout current = loadout.Value;
            if (sequence <= current.LastShot)
            {
                return;
            }

            current.LastShot = sequence;
            WeaponDefinition weapon = WeaponDatabase.Get(current.ActiveId);
            bool valid = weapon != null
                && !health.IsDead
                && !current.Reloading
                && current.GetMagazine(current.ActiveSlot) > 0
                && fireCredits >= 1f
                && IsFinite(origin)
                && IsFinite(direction)
                && direction.sqrMagnitude > 0.5f
                && Vector3.Distance(origin, controller.ServerEyePosition) <= OriginTolerance
                && Vector3.Angle(direction, controller.ServerLookDirection) <= AngleTolerance;

            if (valid)
            {
                fireCredits -= 1f;
                current.SetMagazine(current.ActiveSlot, current.GetMagazine(current.ActiveSlot) - 1);
                float rewind = 0f;
                if (OwnerClientId != NetworkManager.ServerClientId)
                {
                    float rtt = NetworkManager.NetworkConfig.NetworkTransport.GetCurrentRtt(OwnerClientId) / 1000f;
                    rewind = Mathf.Min(rtt * 0.5f + InterpolationDelay, MaxRewind);
                }

                if (ServerBallistics.Instance != null)
                {
                    ServerBallistics.Instance.Fire(this, weapon, origin, direction.normalized, rewind);
                }

                ShotRpc(origin, direction.normalized, weapon.Id);
            }

            loadout.Value = current;
            ServerWriteMagazine(current);
        }

        [Rpc(SendTo.NotOwner)]
        private void ShotRpc(Vector3 origin, Vector3 direction, byte weaponId)
        {
            WeaponDefinition weapon = WeaponDatabase.Get(weaponId);
            if (weapon == null)
            {
                return;
            }

            Vector3 start = origin + direction * 0.6f;
            if (bodyWeapon != null && bodyWeapon.CurrentVisual != null && bodyWeapon.CurrentVisual.Muzzle != null)
            {
                start = bodyWeapon.CurrentVisual.Muzzle.position;
                bodyWeapon.CurrentVisual.Flash();
            }

            if (audioSource != null && weapon.FireSound != null)
            {
                audioSource.PlayOneShot(weapon.FireSound);
            }

            CombatEffects.SpawnTracer(start, direction * weapon.MuzzleVelocity, weapon.Drag, weapon.MaxLifetime);
        }

        [Rpc(SendTo.Server)]
        private void ReloadRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || health.IsDead)
            {
                return;
            }

            WeaponLoadout current = loadout.Value;
            WeaponDefinition weapon = WeaponDatabase.Get(current.ActiveId);
            int loaded = current.GetMagazine(current.ActiveSlot);
            if (weapon == null || current.Reloading || loaded >= weapon.MaxLoaded(loaded) || inventory.CountAmmo(weapon.Ammo) <= 0)
            {
                return;
            }

            current.Reloading = true;
            serverReloadTactical = loaded > 0;
            serverReloadEnd = Time.time + weapon.ReloadDuration(loaded) * 0.95f;
            loadout.Value = current;
        }

        [Rpc(SendTo.Owner)]
        public void HitConfirmRpc(bool kill, bool headshot)
        {
            LastHitTime = Time.time;
            LastHitKill = kill;
            if (WeaponDatabase.Instance != null)
            {
                PlayLocal(WeaponDatabase.Instance.HitMarkerSound, headshot || kill ? 1f : 0.7f);
            }
        }

        [Rpc(SendTo.Owner)]
        public void PickupFeedbackRpc()
        {
            if (WeaponDatabase.Instance != null)
            {
                PlayLocal(WeaponDatabase.Instance.PickupSound, 0.8f);
            }
        }

        /// <summary>Tijdstip waarop de inventory vol was (voor de melding in de HUD).</summary>
        public float InventoryFullTime { get; private set; } = -10f;

        [Rpc(SendTo.Owner)]
        public void InventoryFullRpc()
        {
            InventoryFullTime = Time.time;
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void BloodRpc(Vector3 position, Vector3 direction)
        {
            CombatEffects.Blood(position, direction);
        }

        private void ServerTick()
        {
            WeaponLoadout current = loadout.Value;
            WeaponDefinition weapon = WeaponDatabase.Get(current.ActiveId);
            fireCredits = weapon != null ? Mathf.Min(fireCredits + Time.deltaTime / weapon.FireInterval, 2f) : 2f;

            if (!current.Reloading || Time.time < serverReloadEnd)
            {
                return;
            }

            current.Reloading = false;
            if (weapon != null)
            {
                int slot = current.ActiveSlot;
                int target = weapon.MagazineSize + (weapon.ChamberRound && serverReloadTactical ? 1 : 0);
                int needed = Mathf.Max(0, target - current.GetMagazine(slot));
                int taken = inventory.ServerConsumeAmmo(weapon.Ammo, needed);
                current.SetMagazine(slot, current.GetMagazine(slot) + taken);
            }

            loadout.Value = current;
            ServerWriteMagazine(current);
        }

        /// <summary>
        /// Zorgt dat het wapen in je hand overeenkomt met het gekozen hotbar-slot.
        /// Wordt door PlayerInventory aangeroepen als de inventory of de keuze verandert.
        /// </summary>
        public void ServerSyncEquip()
        {
            if (!IsServer || inventory == null)
            {
                return;
            }

            WeaponLoadout current = loadout.Value;
            int hotbar = inventory.ActiveHotbar;
            ItemStack stack = hotbar >= 0 ? inventory.Get(hotbar) : ItemStack.Empty;
            ItemDefinition item = stack.Definition;
            WeaponDefinition weapon = item != null ? item.Weapon : null;

            byte wantedId = weapon != null ? weapon.Id : (byte)0;
            byte wantedHotbar = hotbar >= 0 ? (byte)hotbar : PlayerInventory.NoSelection;
            if (current.PrimaryId == wantedId && current.Hotbar == wantedHotbar && (wantedId == 0) == (current.ActiveSlot == 0))
            {
                return;
            }

            current.PrimaryId = wantedId;
            current.SecondaryId = 0;
            current.Hotbar = wantedHotbar;
            current.ActiveSlot = (byte)(weapon != null ? 1 : 0);
            current.PrimaryMagazine = weapon != null ? (byte)Mathf.Min(stack.Data, weapon.MagazineSize + (weapon.ChamberRound ? 1 : 0)) : (byte)0;
            current.Reloading = false;
            loadout.Value = current;
        }

        /// <summary>Schrijft het magazijn terug naar het item in de hotbar (zodat het bewaard blijft).</summary>
        private void ServerWriteMagazine(WeaponLoadout current)
        {
            if (inventory == null || current.ActiveSlot == 0 || current.Hotbar >= PlayerInventory.HotbarSize)
            {
                return;
            }

            ItemStack stack = inventory.Get(current.Hotbar);
            ItemDefinition item = stack.Definition;
            if (item == null || item.Weapon == null || item.Weapon.Id != current.PrimaryId)
            {
                return;
            }

            byte magazine = (byte)current.GetMagazine(current.ActiveSlot);
            if (stack.Data != magazine)
            {
                stack.Data = magazine;
                inventory.ServerSetSlot(current.Hotbar, stack);
            }
        }

        /// <summary>Geef een wapen (console / oppakken). Komt in de inventory, bij voorkeur in de hotbar.</summary>
        public void ServerGive(WeaponDefinition weapon, int magazine, bool select)
        {
            if (!IsServer || weapon == null || inventory == null)
            {
                return;
            }

            ItemDefinition item = ItemDatabase.ForWeapon(weapon);
            if (item == null)
            {
                Debug.LogWarning("[Sweep] Geen item voor wapen " + weapon.name + ". Draai Sweep/Build Item Database.");
                return;
            }

            ItemStack stack = ItemStack.Create(item, 1);
            stack.Data = (byte)Mathf.Clamp(magazine, 0, weapon.MagazineSize + (weapon.ChamberRound ? 1 : 0));
            ItemStack left = inventory.ServerAdd(stack);
            if (!left.IsEmpty && WorldLoot.Instance != null)
            {
                WorldLoot.Instance.SpawnDropped(left, transform.position + transform.forward * 0.8f + Vector3.up * 0.5f, transform.rotation);
            }

            if (select && left.IsEmpty)
            {
                for (int i = 0; i < PlayerInventory.HotbarSize; i++)
                {
                    if (inventory.Get(i).Id == item.Id)
                    {
                        inventory.ServerSelect(i);
                        break;
                    }
                }
            }
        }

        public void ServerAddAmmo(AmmoType type, int amount)
        {
            if (!IsServer || type == AmmoType.None || amount <= 0 || inventory == null)
            {
                return;
            }

            ItemDefinition item = ItemDatabase.ForAmmo(type);
            if (item == null)
            {
                return;
            }

            ItemStack left = inventory.ServerAdd(ItemStack.Create(item, amount));
            if (!left.IsEmpty && WorldLoot.Instance != null)
            {
                WorldLoot.Instance.SpawnDropped(left, transform.position + transform.forward * 0.8f + Vector3.up * 0.5f, transform.rotation);
            }
        }

        /// <summary>Alles uit de inventory (bij doodgaan).</summary>
        public List<ItemStack> ServerStripAll()
        {
            WeaponLoadout current = loadout.Value;
            List<ItemStack> items = inventory != null ? inventory.ServerStripAll() : new List<ItemStack>();
            loadout.Value = new WeaponLoadout { LastShot = current.LastShot, Hotbar = PlayerInventory.NoSelection };
            return items;
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z)
                && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
        }
    }
}
