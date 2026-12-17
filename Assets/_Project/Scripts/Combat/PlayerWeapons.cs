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

        private readonly NetworkVariable<WeaponState> loadout = new NetworkVariable<WeaponState>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private PlayerController controller;
        private PlayerHealth health;
        private PlayerInventory inventory;
        private PlayerVitals vitals;
        private uint shotSequence;
        private float nextFireTime;
        private float localReloadEnd;
        private float aimBlend;
        private float fireCredits = 2f;
        private float serverReloadEnd;
        private bool serverReloadTactical;

        public WeaponState State => loadout.Value;
        public WeaponDefinition ActiveWeapon => WeaponDatabase.Get(loadout.Value.WeaponId);
        public int ActiveSlot => loadout.Value.Slot - 1;
        public ItemStack ActiveItem => inventory != null && ActiveSlot >= 0 ? inventory.GetSlot(ActiveSlot) : ItemStack.Empty;
        public bool IsAiming { get; private set; }
        public float AimBlend => aimBlend;
        public bool IsReloading => loadout.Value.Reloading || Time.time < localReloadEnd;
        public float LastHitTime { get; private set; } = -10f;
        public bool LastHitKill { get; private set; }
        public PlayerController Controller => controller;
        public PlayerHealth Health => health;

        public int DisplayedMagazine
        {
            get
            {
                WeaponState current = loadout.Value;
                int pending = IsOwner ? (int)(shotSequence - current.LastShot) : 0;
                return Mathf.Max(0, current.Magazine - Mathf.Max(0, pending));
            }
        }

        public int ReserveAmmo
        {
            get
            {
                return CountAmmo(ActiveWeapon);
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
            vitals = GetComponent<PlayerVitals>();
        }

        private int CountAmmo(WeaponDefinition weapon)
        {
            ItemDefinition ammoItem = weapon != null ? ItemDatabase.ForAmmo(weapon.Ammo) : null;
            return ammoItem != null && inventory != null ? inventory.CountItem(ammoItem.Id) : 0;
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

            if (IsServer && inventory != null)
            {
                inventory.ServerChanged += ServerSync;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && inventory != null)
            {
                inventory.ServerChanged -= ServerSync;
            }
        }

        private void ServerSync()
        {
            WeaponState current = loadout.Value;
            ItemStack stack = current.Slot > 0 ? inventory.GetSlot(current.Slot - 1) : ItemStack.Empty;
            ItemDefinition definition = stack.Definition;
            byte weaponId = definition != null && definition.Weapon != null ? definition.Weapon.Id : (byte)0;
            byte magazine = weaponId != 0 ? (byte)Mathf.Min(stack.Data, 255) : (byte)0;
            if (weaponId != current.WeaponId)
            {
                current.Reloading = false;
            }

            if (weaponId == current.WeaponId && magazine == current.Magazine && !(weaponId == 0 && current.Reloading))
            {
                return;
            }

            current.WeaponId = weaponId;
            current.Magazine = magazine;
            loadout.Value = current;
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
            bool blocked = controller.InputBlocked || controller.Look.IsFreeLooking || controller.ThirdPerson || health.IsDead || Cursor.lockState != CursorLockMode.Locked || keyboard == null || mouse == null;

            if (!blocked)
            {
                for (int i = 0; i < PlayerInventory.HotbarSize; i++)
                {
                    if (keyboard[Key.Digit1 + i].wasPressedThisFrame)
                    {
                        RequestSlot(i + 1);
                    }
                }

                if (keyboard[Keybinds.Get("Drop item", Key.G)].wasPressedThisFrame && ActiveSlot >= 0 && !ActiveItem.IsEmpty)
                {
                    inventory.RequestDrop(PlayerInventory.SideSelf, ActiveSlot, 0);
                }

                if (weapon == null && ActiveSlot >= 0 && mouse.leftButton.wasPressedThisFrame && vitals != null)
                {
                    ItemDefinition activeDefinition = ActiveItem.Definition;
                    if (activeDefinition != null && activeDefinition.IsUsable)
                    {
                        if (vitals.IsUsing)
                        {
                            vitals.RequestCancel();
                        }
                        else
                        {
                            vitals.RequestUse(ActiveSlot);
                        }
                    }
                }

                if (keyboard[Keybinds.Get("Reload", Key.R)].wasPressedThisFrame)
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
            }

            bool sprinting = controller.Motor.IsSprinting;
            if (IsReloading && sprinting && !health.IsDead)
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

        private void RequestSlot(int slot)
        {
            WeaponState current = loadout.Value;
            localReloadEnd = 0f;
            if (vitals != null)
            {
                vitals.RequestCancel();
            }

            SelectRpc((byte)(current.Slot == slot ? 0 : slot));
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

            WeaponState current = loadout.Value;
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
            float spread = (Mathf.Lerp(weapon.HipSpread, weapon.AimSpread, aimBlend) + weapon.MoveSpreadBonus * moveFactor) * (vitals != null ? vitals.AimShake : 1f);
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

            WeaponState current = loadout.Value;
            if (sequence <= current.LastShot)
            {
                return;
            }

            current.LastShot = sequence;
            WeaponDefinition weapon = WeaponDatabase.Get(current.WeaponId);
            bool valid = weapon != null
                && !health.IsDead
                && !current.Reloading
                && current.Magazine > 0
                && fireCredits >= 1f
                && IsFinite(origin)
                && IsFinite(direction)
                && direction.sqrMagnitude > 0.5f
                && Vector3.Distance(origin, controller.ServerEyePosition) <= OriginTolerance
                && Vector3.Angle(direction, controller.ServerLookDirection) <= AngleTolerance;

            if (valid)
            {
                fireCredits -= 1f;
                current.Magazine--;
                WriteMagazine(current.Slot - 1, current.Magazine);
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

            WeaponState current = loadout.Value;
            WeaponDefinition weapon = WeaponDatabase.Get(current.WeaponId);
            int loaded = current.Magazine;
            if (weapon == null || current.Reloading || loaded >= weapon.MaxLoaded(loaded) || CountAmmo(weapon) <= 0)
            {
                return;
            }

            current.Reloading = true;
            serverReloadTactical = loaded > 0;
            serverReloadEnd = Time.time + weapon.ReloadDuration(loaded) * 0.95f;
            loadout.Value = current;
        }

        [Rpc(SendTo.Server)]
        private void SelectRpc(byte slot, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || health.IsDead || slot > PlayerInventory.HotbarSize)
            {
                return;
            }

            ServerSelect(slot);
        }

        private void ServerSelect(int slot)
        {
            WeaponState current = loadout.Value;
            current.Slot = (byte)slot;
            current.Reloading = false;
            current.WeaponId = 0;
            current.Magazine = 0;
            loadout.Value = current;
            ServerSync();
        }

        private void WriteMagazine(int slot, int magazine)
        {
            ItemStack stack = inventory.GetSlot(slot);
            if (stack.Definition != null && stack.Definition.IsWeapon)
            {
                stack.Data = (ushort)Mathf.Max(0, magazine);
                inventory.SetSlot(slot, stack);
            }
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

        [Rpc(SendTo.ClientsAndHost)]
        public void BloodRpc(Vector3 position, Vector3 direction)
        {
            CombatEffects.Blood(position, direction);
        }

        private void ServerTick()
        {
            WeaponState current = loadout.Value;
            WeaponDefinition weapon = WeaponDatabase.Get(current.WeaponId);
            fireCredits = weapon != null ? Mathf.Min(fireCredits + Time.deltaTime / weapon.FireInterval, 2f) : 2f;

            if (!current.Reloading || Time.time < serverReloadEnd)
            {
                return;
            }

            current.Reloading = false;
            if (weapon != null)
            {
                ItemDefinition ammoItem = ItemDatabase.ForAmmo(weapon.Ammo);
                int target = weapon.MagazineSize + (weapon.ChamberRound && serverReloadTactical ? 1 : 0);
                int needed = Mathf.Max(0, target - current.Magazine);
                int taken = ammoItem != null ? Mathf.Min(needed, inventory.CountItem(ammoItem.Id)) : 0;
                if (taken > 0 && inventory.ServerRemove(ammoItem.Id, taken))
                {
                    current.Magazine = (byte)(current.Magazine + taken);
                    WriteMagazine(current.Slot - 1, current.Magazine);
                }
            }

            loadout.Value = current;
        }

        public void ServerGive(WeaponDefinition weapon, int magazine, bool select)
        {
            ItemDefinition item = ItemDatabase.ForWeapon(weapon);
            if (!IsServer || item == null)
            {
                return;
            }

            ItemStack stack = item.Create(1);
            stack.Data = (ushort)Mathf.Clamp(magazine, 0, weapon.MagazineSize + (weapon.ChamberRound ? 1 : 0));
            inventory.ServerAddOrDrop(stack);
            if (!select)
            {
                return;
            }

            for (int i = 0; i < PlayerInventory.HotbarSize; i++)
            {
                if (inventory.GetSlot(i).Id == item.Id)
                {
                    ServerSelect(i + 1);
                    return;
                }
            }
        }

        public void ServerAddAmmo(AmmoType type, int amount)
        {
            ItemDefinition item = ItemDatabase.ForAmmo(type);
            if (!IsServer || item == null)
            {
                return;
            }

            while (amount > 0)
            {
                int part = Mathf.Min(amount, item.MaxStack);
                inventory.ServerAddOrDrop(item.Create(part));
                amount -= part;
            }
        }

        public void ServerResetState()
        {
            if (IsServer)
            {
                loadout.Value = new WeaponState { LastShot = loadout.Value.LastShot };
            }
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z)
                && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
        }
    }
}
