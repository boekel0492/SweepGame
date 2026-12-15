using System.Collections.Generic;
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
        private const int MaxAmmo = 999;

        [SerializeField] private ViewmodelWeapon viewmodel;
        [SerializeField] private BodyWeapon bodyWeapon;
        [SerializeField] private AudioSource audioSource;

        private readonly NetworkVariable<WeaponLoadout> loadout = new NetworkVariable<WeaponLoadout>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private PlayerController controller;
        private PlayerHealth health;
        private uint shotSequence;
        private float nextFireTime;
        private float localReloadEnd;
        private float aimBlend;
        private float fireCredits = 2f;
        private float serverReloadEnd;

        public WeaponLoadout Loadout => loadout.Value;
        public WeaponDefinition ActiveWeapon => WeaponDatabase.Get(loadout.Value.ActiveId);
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
                return weapon != null ? loadout.Value.GetAmmo(weapon.Ammo) : 0;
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

            if (!blocked)
            {
                if (keyboard.digit1Key.wasPressedThisFrame)
                {
                    RequestSlot(1);
                }
                else if (keyboard.digit2Key.wasPressedThisFrame)
                {
                    RequestSlot(2);
                }

                if (keyboard.gKey.wasPressedThisFrame && weapon != null)
                {
                    DropRpc();
                }

                if (keyboard.rKey.wasPressedThisFrame)
                {
                    TryReload(weapon);
                }
            }

            bool sprinting = controller.Motor.IsSprinting;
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
            WeaponLoadout current = loadout.Value;
            if (current.GetId(slot) == 0)
            {
                return;
            }

            localReloadEnd = 0f;
            SelectRpc((byte)(current.ActiveSlot == slot ? 0 : slot));
        }

        private void TryReload(WeaponDefinition weapon)
        {
            if (weapon == null || IsReloading || DisplayedMagazine >= weapon.MagazineSize || ReserveAmmo <= 0)
            {
                return;
            }

            localReloadEnd = Time.time + weapon.ReloadTime;
            if (viewmodel != null)
            {
                viewmodel.StartReload(weapon.ReloadTime);
            }

            PlayLocal(weapon.ReloadSound, 1f);
            ReloadRpc();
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
            if (weapon == null || current.Reloading || current.GetMagazine(current.ActiveSlot) >= weapon.MagazineSize || current.GetAmmo(weapon.Ammo) <= 0)
            {
                return;
            }

            current.Reloading = true;
            serverReloadEnd = Time.time + weapon.ReloadTime * 0.95f;
            loadout.Value = current;
        }

        [Rpc(SendTo.Server)]
        private void SelectRpc(byte slot, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || health.IsDead || slot > 2)
            {
                return;
            }

            WeaponLoadout current = loadout.Value;
            if (slot != 0 && current.GetId(slot) == 0)
            {
                return;
            }

            current.ActiveSlot = slot;
            current.Reloading = false;
            loadout.Value = current;
        }

        [Rpc(SendTo.Server)]
        private void DropRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || health.IsDead)
            {
                return;
            }

            WeaponLoadout current = loadout.Value;
            int slot = current.ActiveSlot;
            WeaponDefinition weapon = WeaponDatabase.Get(current.GetId(slot));
            if (weapon == null)
            {
                return;
            }

            DropWeapon(weapon, current.GetMagazine(slot));
            current.SetId(slot, 0);
            current.SetMagazine(slot, 0);
            current.Reloading = false;
            int other = slot == 1 ? 2 : 1;
            current.ActiveSlot = (byte)(current.GetId(other) != 0 ? other : 0);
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
                int needed = weapon.MagazineSize - current.GetMagazine(slot);
                int taken = Mathf.Min(needed, current.GetAmmo(weapon.Ammo));
                current.SetMagazine(slot, current.GetMagazine(slot) + taken);
                current.SetAmmo(weapon.Ammo, current.GetAmmo(weapon.Ammo) - taken);
            }

            loadout.Value = current;
        }

        public void ServerGive(WeaponDefinition weapon, int magazine, bool select)
        {
            if (!IsServer || weapon == null)
            {
                return;
            }

            WeaponLoadout current = loadout.Value;
            int slot = (int)weapon.Slot;
            WeaponDefinition existing = WeaponDatabase.Get(current.GetId(slot));
            if (existing != null)
            {
                DropWeapon(existing, current.GetMagazine(slot));
            }

            current.SetId(slot, weapon.Id);
            current.SetMagazine(slot, Mathf.Min(magazine, weapon.MagazineSize));
            if (select || current.ActiveSlot == 0 || current.ActiveSlot == slot)
            {
                current.ActiveSlot = (byte)slot;
                current.Reloading = false;
            }

            loadout.Value = current;
        }

        public void ServerAddAmmo(AmmoType type, int amount)
        {
            if (!IsServer || type == AmmoType.None || amount <= 0)
            {
                return;
            }

            WeaponLoadout current = loadout.Value;
            current.SetAmmo(type, Mathf.Min(current.GetAmmo(type) + amount, MaxAmmo));
            loadout.Value = current;
        }

        public bool ServerHasFreeSlot(WeaponDefinition weapon)
        {
            return weapon != null && loadout.Value.GetId((int)weapon.Slot) == 0;
        }

        public List<LootItem> ServerTakeLoot(List<LootItem> items)
        {
            List<LootItem> remaining = new List<LootItem>();
            foreach (LootItem item in items)
            {
                if (item.Kind == LootKind.Ammo)
                {
                    ServerAddAmmo(item.Ammo, item.Amount);
                    continue;
                }

                WeaponDefinition weapon = WeaponDatabase.Get(item.WeaponId);
                if (weapon != null && ServerHasFreeSlot(weapon))
                {
                    ServerGive(weapon, item.Magazine, false);
                }
                else
                {
                    remaining.Add(item);
                }
            }

            return remaining;
        }

        public List<LootItem> ServerStripAll()
        {
            List<LootItem> items = new List<LootItem>();
            WeaponLoadout current = loadout.Value;
            for (int slot = 1; slot <= 2; slot++)
            {
                if (current.GetId(slot) != 0)
                {
                    items.Add(LootItem.ForWeapon(current.GetId(slot), current.GetMagazine(slot)));
                }
            }

            AddAmmoItem(items, AmmoType.Rifle762, current.RifleAmmo);
            AddAmmoItem(items, AmmoType.Pistol9mm, current.PistolAmmo);
            AddAmmoItem(items, AmmoType.Sniper308, current.SniperAmmo);

            loadout.Value = new WeaponLoadout { LastShot = current.LastShot };
            return items;
        }

        private static void AddAmmoItem(List<LootItem> items, AmmoType type, int amount)
        {
            if (amount > 0)
            {
                items.Add(LootItem.ForAmmo(type, amount));
            }
        }

        private void DropWeapon(WeaponDefinition weapon, int magazine)
        {
            if (WorldLoot.Instance == null)
            {
                return;
            }

            Vector3 position = transform.position + transform.forward * 0.8f + Vector3.up * 0.5f;
            WorldLoot.Instance.SpawnDropped(LootItem.ForWeapon(weapon.Id, magazine), position, transform.rotation);
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z)
                && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
        }
    }
}
