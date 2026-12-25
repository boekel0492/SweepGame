using Sweep.Items;
using Sweep.Player;
using Sweep.UI;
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
        /// <summary>Tijd per kogel bij het vullen van een magazijn (AK-magazijn vol = 9 s).</summary>
        public const float FillRoundTime = 0.3f;
        /// <summary>Binnen deze tijd nog een keer R = het oude magazijn laten vallen (sneller).</summary>
        private const float DoubleTapWindow = 0.35f;

        [SerializeField] private ViewmodelWeapon viewmodel;
        [SerializeField] private BodyWeapon bodyWeapon;
        [SerializeField] private AudioSource audioSource;
        // Schoten hebben een eigen bron: ver te horen (andere spelers), los van de zachte reload-geluiden.
        private AudioSource shotSource;

        private readonly NetworkVariable<WeaponState> loadout = new NetworkVariable<WeaponState>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<MagazineFill> fill = new NetworkVariable<MagazineFill>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private PlayerController controller;
        private PlayerHealth health;
        private PlayerInventory inventory;
        private PlayerVitals vitals;
        private uint shotSequence;
        private float nextFireTime;
        // Slijtage: geklemd wapen. Server beslist (serverJammed), de eigenaar krijgt het door via JamRpc.
        private bool serverJammed;
        private bool localJammed;

        /// <summary>Staat van het wapen in je hand, 0..1 (1 = nieuw). -1 als je geen wapen vasthoudt.</summary>
        public float ActiveCondition
        {
            get
            {
                WeaponState current = loadout.Value;
                if (current.Slot == 0 || inventory == null)
                {
                    return -1f;
                }

                ItemStack stack = inventory.GetSlot(current.Slot - 1);
                return stack.Definition != null && stack.Definition.IsWeapon ? WeaponCondition(stack) : -1f;
            }
        }

        public bool IsJammed => localJammed;

        /// <summary>Dev (alleen als host): staat van het wapen in je hand zetten, 0..100%.</summary>
        public void DevSetCondition(float percent)
        {
            WeaponState current = loadout.Value;
            if (!IsServer || current.Slot == 0)
            {
                DevConsole.Print("Alleen als host, met een wapen in je hand.");
                return;
            }

            ItemStack stack = inventory.GetSlot(current.Slot - 1);
            if (stack.Definition == null || !stack.Definition.IsWeapon)
            {
                return;
            }

            stack.Fresh = (ushort)Mathf.Clamp(Mathf.RoundToInt(percent * 10f), 0, ItemStack.FullFresh);
            inventory.SetSlot(current.Slot - 1, stack);
            DevConsole.Print(stack.Definition.DisplayName + ": staat " + Mathf.RoundToInt(percent) + "%");
        }

        public static float WeaponCondition(ItemStack stack)
        {
            return Mathf.Clamp01(stack.Fresh / (float)ItemStack.FullFresh);
        }
        private float localReloadEnd;
        private float aimBlend;
        private float fireCredits = 2f;
        private float serverReloadEnd;
        private bool serverReloadTactical;
        private bool serverReloadSwap;
        private bool serverReloadHadOld;
        private bool serverReloadEmpty;
        private bool serverReloadDrop;
        private float serverReloadStart;
        private float serverReloadDuration;
        private int serverSingleTotal;
        private int serverSingleLoaded;
        private ushort serverFillAmmo;
        private ushort serverFillMagazine;
        private float reloadPressTime = -10f;
        private bool localReloadSwap;
        private bool localReloadHadOld;
        private bool localReloadEmpty;
        private bool localReloadDrop;

        public WeaponState State => loadout.Value;
        public WeaponDefinition ActiveWeapon => WeaponDatabase.Get(loadout.Value.WeaponId);
        public int ActiveSlot => loadout.Value.Slot - 1;
        public ItemStack ActiveItem => inventory != null && ActiveSlot >= 0 ? inventory.GetSlot(ActiveSlot) : ItemStack.Empty;
        public bool IsAiming { get; private set; }
        public float AimBlend => aimBlend;
        /// <summary>Onderdelen op het wapen in je hand (WeaponMods).</summary>
        public ushort ActiveMods => loadout.Value.Mods;
        public bool IsReloading => loadout.Value.Reloading || Time.time < localReloadEnd;
        public float LastHitTime { get; private set; } = -10f;
        public bool LastHitKill { get; private set; }
        public PlayerController Controller => controller;
        public PlayerHealth Health => health;
        public bool IsFilling => fill.Value.Slot > 0;
        public int FillSlot => fill.Value.Slot - 1;

        /// <summary>Voortgang van de kogel die er nu in gaat (0..1).</summary>
        public float FillProgress
        {
            get
            {
                MagazineFill current = fill.Value;
                if (current.Slot == 0 || current.RoundTime <= 0f || NetworkManager == null)
                {
                    return 0f;
                }

                return Mathf.Clamp01((float)((NetworkManager.ServerTime.Time - current.RoundStart) / current.RoundTime));
            }
        }

        public int DisplayedMagazine
        {
            get
            {
                WeaponState current = loadout.Value;
                int pending = IsOwner ? (int)(shotSequence - current.LastShot) : 0;
                return Mathf.Max(0, current.Magazine - Mathf.Max(0, pending));
            }
        }

        /// <summary>Magazijnwapens: kogels in je reserve-magazijnen. M24: losse kogels.</summary>
        public int ReserveAmmo
        {
            get
            {
                WeaponDefinition weapon = ActiveWeapon;
                return weapon != null && weapon.Reload == ReloadStyle.Magazine ? SpareMagazineRounds(weapon) : CountAmmo(weapon);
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

        private int SpareMagazineRounds(WeaponDefinition weapon)
        {
            int total = 0;
            for (int i = 0; inventory != null && i < inventory.SlotCount; i++)
            {
                ItemStack stack = inventory.GetSlot(i);
                ItemDefinition definition = stack.Definition;
                if (definition != null && definition.FitsWeapon(weapon))
                {
                    total += stack.Data;
                }
            }

            return total;
        }

        /// <summary>Het volste magazijn in je inventaris dat in dit wapen past (-1 = geen met kogels).</summary>
        private int FindBestMagazine(WeaponDefinition weapon)
        {
            int best = -1;
            int bestRounds = 0;
            for (int i = 0; inventory != null && i < inventory.SlotCount; i++)
            {
                ItemStack stack = inventory.GetSlot(i);
                ItemDefinition definition = stack.Definition;
                if (definition != null && definition.FitsWeapon(weapon) && stack.Data > bestRounds)
                {
                    best = i;
                    bestRounds = stack.Data;
                }
            }

            return best;
        }

        public override void OnNetworkSpawn()
        {
            if (audioSource != null)
            {
                audioSource.spatialBlend = IsOwner ? 0f : 1f;
                audioSource.minDistance = 2f;
                audioSource.maxDistance = 40f;
                audioSource.rolloffMode = AudioRolloffMode.Logarithmic;
                audioSource.dopplerLevel = 0f;

                if (shotSource == null)
                {
                    shotSource = gameObject.AddComponent<AudioSource>();
                }

                shotSource.playOnAwake = false;
                shotSource.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
                shotSource.spatialBlend = IsOwner ? 0f : 1f;
                shotSource.minDistance = 15f;
                shotSource.maxDistance = 900f;
                shotSource.rolloffMode = AudioRolloffMode.Logarithmic;
                shotSource.dopplerLevel = 0f;
            }

            if (IsOwner)
            {
                shotSequence = loadout.Value.LastShot;
                if (viewmodel != null)
                {
                    viewmodel.PlaySound = PlayOwnerSound;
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
            byte magazine = weaponId != 0 ? (byte)WeaponLoad.Rounds(stack.Data) : (byte)0;
            ushort mods = weaponId != 0 ? stack.Mods : (ushort)0;
            if (weaponId != current.WeaponId)
            {
                current.Reloading = false;
            }

            if (weaponId == current.WeaponId && magazine == current.Magazine && mods == current.Mods && !(weaponId == 0 && current.Reloading))
            {
                return;
            }

            current.WeaponId = weaponId;
            current.Magazine = magazine;
            current.Mods = mods;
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

                if (localJammed && weapon != null && keyboard[Keybinds.Get("Reload", Key.R)].wasPressedThisFrame)
                {
                    // Klemmend wapen: R = grendel naar achter en de patroon eruit, daarna kun je weer schieten.
                    localJammed = false;
                    nextFireTime = Time.time + 0.9f;
                    PlayOwnerSound(weapon.BoltPullSound != null ? weapon.BoltPullSound : weapon.CycleSound, 0.9f);
                    if (viewmodel != null)
                    {
                        viewmodel.Kick(weapon);
                    }

                    ClearJamRpc();
                }
                else if (keyboard[Keybinds.Get("Reload", Key.R)].wasPressedThisFrame)
                {
                    if (IsFilling)
                    {
                        RequestStopFill();
                    }

                    if (IsReloading)
                    {
                        // Snel 2x R = het oude magazijn laten vallen (sneller). Later R = afbreken, je verliest niks.
                        if (localReloadSwap && localReloadHadOld && !localReloadDrop && Time.time - reloadPressTime < DoubleTapWindow)
                        {
                            SwitchToDrop(weapon);
                        }
                        else
                        {
                            CancelReload();
                        }
                    }
                    else
                    {
                        reloadPressTime = Time.time;
                        TryReload(weapon);
                    }
                }

                // Wapen bekijken (T, in te stellen als "Inspect weapon").
                if (weapon != null && viewmodel != null && !IsReloading && !mouse.rightButton.isPressed
                    && keyboard[Keybinds.Get("Inspect weapon", Key.T)].wasPressedThisFrame)
                {
                    viewmodel.StartInspect();
                }
            }

            bool sprinting = controller.Motor.IsSprinting;
            if (IsReloading && sprinting && !health.IsDead)
            {
                CancelReload();
            }

            // Vullen kan lopend, maar niet sprintend.
            if (IsFilling && sprinting)
            {
                RequestStopFill();
            }
            IsAiming = !blocked && weapon != null && mouse.rightButton.isPressed && !IsReloading && !sprinting;
            aimBlend = Mathf.MoveTowards(aimBlend, IsAiming ? 1f : 0f, Time.deltaTime * 6f);
            if (viewmodel != null && (IsAiming || IsReloading || sprinting || (!blocked && mouse.leftButton.wasPressedThisFrame)))
            {
                viewmodel.CancelInspect();
            }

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

            if (IsFilling)
            {
                // Eerst stoppen met vullen, dan pas schieten.
                RequestStopFill();
                nextFireTime = Time.time + 0.25f;
                return;
            }

            if (localJammed || ActiveCondition == 0f)
            {
                // Geklemd of kapot: alleen een droge klik.
                if (pressed)
                {
                    nextFireTime = Time.time + 0.25f;
                    PlayOwnerSound(weapon.DrySound, 0.8f);
                }
            }
            else if (DisplayedMagazine > 0)
            {
                Fire(weapon);
            }
            else if (pressed)
            {
                nextFireTime = Time.time + 0.25f;
                PlayOwnerSound(weapon.DrySound, 0.8f);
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
            if (weapon != null && weapon.Reload == ReloadStyle.Magazine)
            {
                TrySwapMagazine(weapon);
                return;
            }

            int loaded = DisplayedMagazine;
            if (weapon == null || IsReloading || loaded >= weapon.MaxLoaded(loaded) || ReserveAmmo <= 0)
            {
                return;
            }

            int rounds = Mathf.Min(ReserveAmmo, weapon.MaxLoaded(loaded) - loaded);
            float duration = weapon.Reload == ReloadStyle.SingleRounds ? weapon.SingleRoundsDuration(rounds) : weapon.ReloadDuration(loaded);
            localReloadEnd = Time.time + duration;
            localReloadSwap = false;
            if (viewmodel != null)
            {
                viewmodel.StartReload(duration, loaded == 0, rounds);
            }

            ReloadRpc();
        }

        private void TrySwapMagazine(WeaponDefinition weapon)
        {
            if (IsReloading)
            {
                return;
            }

            int loaded = DisplayedMagazine;
            int chambered = weapon.ChamberRound && loaded > 0 ? 1 : 0;
            int magSlot = FindBestMagazine(weapon);
            if (magSlot < 0 || inventory.GetSlot(magSlot).Data <= loaded - chambered)
            {
                // De server zegt wat er mis is ("geen gevuld magazijn").
                ReloadRpc();
                return;
            }

            bool hasOld = WeaponLoad.MagazineId(ActiveItem.Data) != 0;
            bool empty = loaded == 0;
            float duration = weapon.MagazineSwapDuration(hasOld, empty, false);
            localReloadEnd = Time.time + duration;
            localReloadSwap = true;
            localReloadHadOld = hasOld;
            localReloadEmpty = empty;
            localReloadDrop = false;
            if (viewmodel != null)
            {
                viewmodel.StartReload(duration, empty, 0);
            }

            ReloadRpc();
        }

        private void SwitchToDrop(WeaponDefinition weapon)
        {
            if (weapon == null)
            {
                return;
            }

            localReloadDrop = true;
            float duration = weapon.MagazineSwapDuration(true, localReloadEmpty, true);
            localReloadEnd = reloadPressTime + duration;
            if (viewmodel != null)
            {
                viewmodel.StartReload(Mathf.Max(0.2f, localReloadEnd - Time.time), localReloadEmpty, 0);
            }

            DropMagazineRpc();
        }

        [Rpc(SendTo.Server)]
        private void DropMagazineRpc(RpcParams rpcParams = default)
        {
            WeaponState current = loadout.Value;
            WeaponDefinition weapon = WeaponDatabase.Get(current.WeaponId);
            if (rpcParams.Receive.SenderClientId != OwnerClientId || weapon == null || !current.Reloading || !serverReloadSwap || !serverReloadHadOld || serverReloadDrop)
            {
                return;
            }

            serverReloadDrop = true;
            serverReloadEnd = serverReloadStart + weapon.MagazineSwapDuration(true, serverReloadEmpty, true) * 0.95f;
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

            PlayShot(weapon.RandomFireSound());
            if (weapon.Mode == FireMode.BoltAction)
            {
                PlayLocalDelayed(weapon.CycleSound, 0.35f);
            }

            // Tracer vanaf de loop in beeld, richting het punt waar de kogel echt heen gaat (vanuit de camera).
            Vector3 visualStart = origin + view.right * 0.08f - view.up * 0.06f + direction * 0.6f;
            if (viewmodel != null && viewmodel.CurrentVisual != null && viewmodel.CurrentVisual.Muzzle != null)
            {
                visualStart = viewmodel.CurrentVisual.Muzzle.position;
            }

            Vector3 target = Physics.Raycast(origin, direction, out RaycastHit aimHit, 600f, CombatEffects.WorldMask, QueryTriggerInteraction.Ignore)
                ? aimHit.point
                : origin + direction * 600f;
            Vector3 tracerDirection = (target - visualStart).sqrMagnitude > 1f ? (target - visualStart).normalized : direction;
            CombatEffects.SpawnTracer(visualStart, tracerDirection * weapon.MuzzleVelocity, weapon.Drag, weapon.MaxLifetime);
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

        /// <summary>Wapengeluid van jezelf: hier afspelen en naar de andere spelers sturen (3D bij hen).</summary>
        private void PlayOwnerSound(AudioClip clip, float volume)
        {
            PlayLocal(clip, volume);
            WeaponDefinition weapon = ActiveWeapon;
            WeaponSoundId id = weapon != null ? weapon.IdOf(clip) : WeaponSoundId.None;
            if (id != WeaponSoundId.None && IsSpawned)
            {
                WeaponSoundRpc(weapon.Id, (byte)id, volume);
            }
        }

        [Rpc(SendTo.NotOwner)]
        private void WeaponSoundRpc(byte weaponId, byte soundId, float volume)
        {
            WeaponDefinition weapon = WeaponDatabase.Get(weaponId);
            if (weapon != null)
            {
                PlayLocal(weapon.Sound((WeaponSoundId)soundId), Mathf.Clamp01(volume));
            }
        }

        [Rpc(SendTo.Everyone)]
        private void FillSoundRpc()
        {
            if (WeaponDatabase.Instance != null)
            {
                PlayLocal(WeaponDatabase.Instance.FillSound, 0.6f);
            }
        }

        private void PlayShot(AudioClip clip)
        {
            AudioSource source = shotSource != null ? shotSource : audioSource;
            if (clip != null && source != null)
            {
                // Demper: veel zachter en dunner, dus ook op minder afstand te horen.
                bool suppressed = WeaponMods.HasSuppressor(loadout.Value.Mods);
                source.pitch = Random.Range(0.96f, 1.04f) * (suppressed ? 1.35f : 1f);
                source.PlayOneShot(clip, suppressed ? 0.22f : 1f);
            }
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
                controller.Look.SetAim(aimBlend, WeaponMods.AimFov(weapon, loadout.Value.Mods));
                if (viewmodel != null)
                {
                    viewmodel.SetWeapon(weapon);
                    ItemDefinition top = inventory.GetSlot(PlayerInventory.WearIndex(WearSlot.Bovenlijf)).Definition;
                    ItemDefinition hands = inventory.GetSlot(PlayerInventory.WearIndex(WearSlot.Handen)).Definition;
                    viewmodel.SetClothing(top != null, top != null ? top.WearColor : Color.gray, hands != null || (top != null && top.FullOutfit));
                    viewmodel.SetMods(loadout.Value.Mods);
                    viewmodel.Tick(aimBlend, IsReloading, Time.deltaTime);
                }
            }

            if (bodyWeapon != null)
            {
                bodyWeapon.SetWeapon(weapon);
                if (bodyWeapon.CurrentVisual != null)
                {
                    bodyWeapon.CurrentVisual.ApplyMods(loadout.Value.Mods);
                }

                bodyWeapon.Tick(controller.LookPitch, controller.Motor.CrouchBlend, loadout.Value.Reloading);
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

            if (valid && serverJammed)
            {
                valid = false;
            }

            if (valid)
            {
                // Slijtage: kapot = niet schieten; versleten = kans dat hij klemt (de kogel blijft zitten).
                ItemStack weaponStack = inventory.GetSlot(current.Slot - 1);
                float condition = WeaponCondition(weaponStack);
                if (condition <= 0f)
                {
                    valid = false;
                    inventory.ServerMessage("Je " + weapon.DisplayName + " is kapot. Sleep wapenonderhoud erop.");
                }
                else if (condition < 0.5f && Random.value < weapon.JamChanceWorn * (0.5f - condition) / 0.5f)
                {
                    valid = false;
                    serverJammed = true;
                    inventory.ServerMessage("Je wapen klemt! Druk op R.");
                    JamRpc();
                }
            }

            if (valid)
            {
                ServerStopFill();
                fireCredits -= 1f;
                ServerWear(current.Slot - 1, weapon);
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
                GuardNpc.ServerNoise(origin, WeaponMods.HasSuppressor(loadout.Value.Mods) ? 16f : 90f, health);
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
                bodyWeapon.Kick();
            }

            PlayShot(weapon.RandomFireSound());
            if (weapon.Mode == FireMode.BoltAction)
            {
                PlayLocalDelayed(weapon.CycleSound, 0.35f);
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
            if (weapon != null && weapon.Reload == ReloadStyle.Magazine)
            {
                ServerStartSwap(weapon, current);
                return;
            }

            if (weapon == null || current.Reloading || loaded >= weapon.MaxLoaded(loaded) || CountAmmo(weapon) <= 0)
            {
                return;
            }

            serverReloadSwap = false;
            current.Reloading = true;
            serverReloadTactical = loaded > 0;
            int rounds = Mathf.Min(CountAmmo(weapon), weapon.MaxLoaded(loaded) - loaded);
            bool single = weapon.Reload == ReloadStyle.SingleRounds;
            serverSingleTotal = single ? rounds : 0;
            serverSingleLoaded = 0;
            serverReloadDuration = single ? weapon.SingleRoundsDuration(rounds) : weapon.ReloadDuration(loaded);
            serverReloadStart = Time.time;
            serverReloadEnd = Time.time + serverReloadDuration * 0.95f;
            loadout.Value = current;
        }

        private void ServerStartSwap(WeaponDefinition weapon, WeaponState current)
        {
            if (current.Reloading)
            {
                return;
            }

            int loaded = current.Magazine;
            int chambered = weapon.ChamberRound && loaded > 0 ? 1 : 0;
            int magSlot = FindBestMagazine(weapon);
            if (magSlot < 0)
            {
                inventory.ServerMessage("Geen gevuld magazijn. Sleep kogels op een magazijn.");
                return;
            }

            if (inventory.GetSlot(magSlot).Data <= loaded - chambered)
            {
                inventory.ServerMessage("Je andere magazijnen zijn niet voller");
                return;
            }

            ServerStopFill();
            ItemStack weaponStack = inventory.GetSlot(current.Slot - 1);
            serverSingleTotal = 0;
            serverReloadSwap = true;
            serverReloadHadOld = WeaponLoad.MagazineId(weaponStack.Data) != 0;
            serverReloadEmpty = loaded == 0;
            serverReloadDrop = false;
            serverReloadStart = Time.time;
            serverReloadEnd = Time.time + weapon.MagazineSwapDuration(serverReloadHadOld, serverReloadEmpty, false) * 0.95f;
            current.Reloading = true;
            loadout.Value = current;
        }

        /// <summary>Einde van een magazijnwissel: oud magazijn eruit (tas of grond), volste magazijn erin.</summary>
        private void ServerSwapMagazine(WeaponDefinition weapon, ref WeaponState current)
        {
            int slot = current.Slot - 1;
            ItemStack weaponStack = inventory.GetSlot(slot);
            int magSlot = FindBestMagazine(weapon);
            if (weaponStack.Definition == null || weaponStack.Definition.Weapon != weapon || magSlot < 0)
            {
                return;
            }

            ItemStack fresh = inventory.GetSlot(magSlot);
            int loaded = current.Magazine;
            int chambered = weapon.ChamberRound && loaded > 0 ? 1 : 0;
            int oldRounds = Mathf.Max(0, loaded - chambered);
            ushort oldId = WeaponLoad.MagazineId(weaponStack.Data);
            ItemDefinition oldDefinition = oldId != 0 ? ItemDatabase.Get(oldId) : null;

            inventory.SetSlot(magSlot, ItemStack.Empty);
            if (oldDefinition != null)
            {
                ItemStack old = oldDefinition.Create(1);
                old.Data = (ushort)oldRounds;
                if (serverReloadDrop)
                {
                    inventory.ServerDrop(old);
                }
                else
                {
                    // Terug in de tas, op de plek waar het nieuwe magazijn zat.
                    inventory.SetSlot(magSlot, old);
                }
            }
            else if (oldRounds > 0)
            {
                // Oude save zonder magazijn: de losse kogels gaan terug in de tas.
                ItemDefinition ammo = ItemDatabase.ForAmmo(weapon.Ammo);
                for (int left = oldRounds; ammo != null && left > 0;)
                {
                    int part = Mathf.Min(left, Mathf.Max(1, ammo.MaxStack));
                    inventory.ServerAddOrDrop(ammo.Create(part));
                    left -= part;
                }
            }

            int total = fresh.Data + chambered;
            weaponStack = inventory.GetSlot(slot);
            weaponStack.Data = WeaponLoad.Pack(fresh.Id, total);
            inventory.SetSlot(slot, weaponStack);
            current.Magazine = (byte)Mathf.Clamp(total, 0, 255);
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
            serverJammed = false;
            ClearJamOwnerRpc();
            WeaponState current = loadout.Value;
            current.Slot = (byte)slot;
            current.Reloading = false;
            current.WeaponId = 0;
            current.Magazine = 0;
            loadout.Value = current;
            ServerSync();
        }

        private void ServerWear(int slot, WeaponDefinition weapon)
        {
            ItemStack stack = inventory.GetSlot(slot);
            if (stack.Definition == null || !stack.Definition.IsWeapon || stack.Fresh == 0)
            {
                return;
            }

            stack.Fresh = (ushort)Mathf.Max(0, stack.Fresh - Mathf.Max(1, weapon.WearPerShot));
            inventory.SetSlot(slot, stack);
            if (stack.Fresh == 0)
            {
                inventory.ServerMessage("Je " + weapon.DisplayName + " is kapot gegaan.");
            }
        }

        [Rpc(SendTo.Owner)]
        private void JamRpc()
        {
            localJammed = true;
            WeaponDefinition weapon = ActiveWeapon;
            if (weapon != null)
            {
                PlayOwnerSound(weapon.DrySound, 1f);
            }
        }

        [Rpc(SendTo.Server)]
        private void ClearJamRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId == OwnerClientId)
            {
                serverJammed = false;
            }
        }

        /// <summary>Wapenonderhoud op een wapen slepen: staat omhoog, klemmen opgeheven.</summary>
        private void ServerRepair(int kitSlot, int weaponSlot)
        {
            ItemStack kit = inventory.GetSlot(kitSlot);
            ItemStack weaponStack = inventory.GetSlot(weaponSlot);
            ItemDefinition kitDefinition = kit.Definition;
            if (kitDefinition == null || weaponStack.Definition == null || !weaponStack.Definition.IsWeapon)
            {
                return;
            }

            if (weaponStack.Fresh >= ItemStack.FullFresh)
            {
                inventory.ServerMessage("Dit wapen is al in topstaat");
                return;
            }

            weaponStack.Fresh = (ushort)Mathf.Min(ItemStack.FullFresh, weaponStack.Fresh + Mathf.RoundToInt(kitDefinition.WeaponRepair * ItemStack.FullFresh));
            inventory.SetSlot(weaponSlot, weaponStack);
            inventory.SetSlot(kitSlot, kit.WithAmount(kit.Amount - 1));
            serverJammed = false;
            ClearJamOwnerRpc();
            inventory.ServerMessage(weaponStack.Definition.DisplayName + " onderhouden: " + Mathf.RoundToInt(WeaponCondition(weaponStack) * 100f) + "%");
            PickupFeedbackRpc();
        }

        [Rpc(SendTo.Owner)]
        private void ClearJamOwnerRpc()
        {
            localJammed = false;
        }

        private void WriteMagazine(int slot, int magazine)
        {
            ItemStack stack = inventory.GetSlot(slot);
            if (stack.Definition != null && stack.Definition.IsWeapon)
            {
                stack.Data = WeaponLoad.Pack(WeaponLoad.MagazineId(stack.Data), magazine);
                inventory.SetSlot(slot, stack);
            }
        }

        [Rpc(SendTo.Owner)]
        public void HitConfirmRpc(bool kill, bool headshot, Vector3 point, float damage, byte zone)
        {
            LastHitTime = Time.time;
            LastHitKill = kill;
            HitFeedback.Show(point, damage, (HitZone)zone, kill);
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
            ServerFillTick();

            // Onderdelen (demper/red dot/camo) van het wapen in je hand meesturen naar iedereen.
            ushort mods = weapon != null && current.Slot > 0 ? inventory.GetSlot(current.Slot - 1).Mods : (ushort)0;
            if (mods != current.Mods)
            {
                current.Mods = mods;
                loadout.Value = current;
            }

            if (current.Reloading && weapon != null && serverSingleTotal > 0 && Time.time < serverReloadEnd)
            {
                // M24: elke kogel telt meteen. Afbreken houdt wat er al in zit.
                float phase = (Time.time - serverReloadStart) / Mathf.Max(0.01f, serverReloadDuration);
                float segment = (WeaponDefinition.SingleRoundsEnd - WeaponDefinition.SingleRoundsStart) / serverSingleTotal;
                int due = Mathf.Clamp(Mathf.FloorToInt((phase - WeaponDefinition.SingleRoundsStart) / segment), 0, serverSingleTotal);
                if (due > serverSingleLoaded)
                {
                    LoadSingleRounds(weapon, ref current, due);
                    loadout.Value = current;
                }

                return;
            }

            if (!current.Reloading || Time.time < serverReloadEnd)
            {
                return;
            }

            current.Reloading = false;
            if (weapon != null && serverReloadSwap)
            {
                ServerSwapMagazine(weapon, ref current);
            }
            else if (weapon != null && serverSingleTotal > 0)
            {
                LoadSingleRounds(weapon, ref current, serverSingleTotal);
                serverSingleTotal = 0;
            }
            else if (weapon != null)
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

        private void LoadSingleRounds(WeaponDefinition weapon, ref WeaponState current, int upTo)
        {
            ItemDefinition ammoItem = ItemDatabase.ForAmmo(weapon.Ammo);
            int wanted = Mathf.Min(upTo - serverSingleLoaded, weapon.MaxLoaded(current.Magazine) - current.Magazine);
            int taken = ammoItem != null ? Mathf.Min(wanted, inventory.CountItem(ammoItem.Id)) : 0;
            if (taken > 0 && inventory.ServerRemove(ammoItem.Id, taken))
            {
                current.Magazine = (byte)(current.Magazine + taken);
                serverSingleLoaded += taken;
                WriteMagazine(current.Slot - 1, current.Magazine);
            }
            else
            {
                serverSingleLoaded = upTo;
            }
        }

        public void ServerGive(WeaponDefinition weapon, int magazine, bool select)
        {
            ItemDefinition item = ItemDatabase.ForWeapon(weapon);
            if (!IsServer || item == null)
            {
                return;
            }

            ItemStack stack = item.Create(1);
            ItemDefinition magazineItem = weapon.Reload == ReloadStyle.Magazine ? ItemDatabase.DefaultMagazine(weapon) : null;
            if (magazineItem != null)
            {
                // Met een vol magazijn erin, plus een leeg reserve-magazijn om zelf te vullen.
                stack.Data = WeaponLoad.Pack(magazineItem.Id, Mathf.Clamp(magazine, 0, magazineItem.MagazineCapacity));
                inventory.ServerAddOrDrop(stack);
                inventory.ServerAddOrDrop(magazineItem.Create(1));
            }
            else
            {
                stack.Data = WeaponLoad.Pack(0, Mathf.Clamp(magazine, 0, weapon.MagazineSize));
                inventory.ServerAddOrDrop(stack);
            }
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

        // ---------- Magazijnen vullen ----------

        /// <summary>Vul het magazijn in dit vak met kogels uit je inventaris (knop in het inventaris).</summary>
        public void RequestFill(int magazineSlot)
        {
            FillRpc((byte)Mathf.Clamp(magazineSlot, 0, 255));
        }

        public void RequestStopFill()
        {
            StopFillRpc();
        }

        [Rpc(SendTo.Server)]
        private void FillRpc(byte magazineSlot, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || health.IsDead)
            {
                return;
            }

            ItemDefinition magazine = inventory.GetSlot(magazineSlot).Definition;
            ItemDefinition ammo = magazine != null && magazine.IsMagazine ? ItemDatabase.ForAmmo(magazine.MagazineAmmo) : null;
            if (ammo == null || inventory.CountItem(ammo.Id) <= 0)
            {
                inventory.ServerMessage("Geen passende munitie");
                return;
            }

            ServerStartFill(magazineSlot, ammo.Id);
        }

        [Rpc(SendTo.Server)]
        private void StopFillRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId == OwnerClientId)
            {
                ServerStopFill();
            }
        }

        /// <summary>
        /// Aangeroepen door de inventaris als je iets op iets anders sleept (allebei in je eigen inventaris).
        /// Kogels op een magazijn = vullen (kost tijd). Magazijn op kogels = leeghalen.
        /// Geeft true als het hier is afgehandeld.
        /// </summary>
        public bool ServerHandleDrop(int fromSlot, int toSlot)
        {
            if (!IsServer || health.IsDead)
            {
                return false;
            }

            ItemStack from = inventory.GetSlot(fromSlot);
            ItemStack to = inventory.GetSlot(toSlot);
            ItemDefinition fromDefinition = from.Definition;
            ItemDefinition toDefinition = to.Definition;
            if (fromDefinition == null || toDefinition == null)
            {
                return false;
            }

            if (toDefinition.IsMagazine && fromDefinition.Category == ItemCategory.Munitie && !fromDefinition.IsMagazine && fromDefinition.Ammo == toDefinition.MagazineAmmo)
            {
                ServerStartFill(toSlot, fromDefinition.Id);
                return true;
            }

            if (fromDefinition.IsMagazine && toDefinition.Category == ItemCategory.Munitie && !toDefinition.IsMagazine && toDefinition.Ammo == fromDefinition.MagazineAmmo)
            {
                ServerUnload(fromSlot, toSlot);
                return true;
            }

            if (fromDefinition.WeaponRepair > 0f && toDefinition.IsWeapon)
            {
                ServerRepair(fromSlot, toSlot);
                return true;
            }

            if (fromDefinition.IsAttachment && toDefinition.IsWeapon)
            {
                ServerAttach(fromSlot, toSlot);
                return true;
            }

            return false;
        }

        /// <summary>Demper, red dot of camo op een wapen zetten (sleep het onderdeel op het wapen).</summary>
        private void ServerAttach(int partSlot, int weaponSlot)
        {
            ItemStack part = inventory.GetSlot(partSlot);
            ItemStack weaponStack = inventory.GetSlot(weaponSlot);
            ItemDefinition partDefinition = part.Definition;
            WeaponDefinition weapon = weaponStack.Definition != null ? weaponStack.Definition.Weapon : null;
            if (partDefinition == null || weapon == null)
            {
                return;
            }

            if (!partDefinition.FitsAttachment(weapon))
            {
                inventory.ServerMessage(partDefinition.DisplayName + " past niet op de " + weapon.DisplayName);
                return;
            }

            ushort mods = weaponStack.Mods;
            switch (partDefinition.Attachment)
            {
                case AttachmentKind.Demper:
                    if (WeaponMods.HasSuppressor(mods))
                    {
                        inventory.ServerMessage("Er zit al een demper op");
                        return;
                    }

                    mods |= WeaponMods.SuppressorBit;
                    break;
                case AttachmentKind.RedDot:
                    if (WeaponMods.HasRedDot(mods) || WeaponMods.HasScope(mods))
                    {
                        inventory.ServerMessage(WeaponMods.HasScope(mods) ? "Haal eerst de scope eraf" : "Er zit al een red dot op");
                        return;
                    }

                    mods |= WeaponMods.RedDotBit;
                    break;
                case AttachmentKind.Scope:
                    if (WeaponMods.HasScope(mods) || WeaponMods.HasRedDot(mods))
                    {
                        inventory.ServerMessage(WeaponMods.HasRedDot(mods) ? "Haal eerst de red dot eraf" : "Er zit al een scope op");
                        return;
                    }

                    mods |= WeaponMods.ScopeBit;
                    break;
                case AttachmentKind.Camo:
                    if (WeaponMods.Camo(mods) == partDefinition.CamoIndex)
                    {
                        inventory.ServerMessage("Deze camo zit er al op");
                        return;
                    }

                    mods = WeaponMods.WithCamo(mods, partDefinition.CamoIndex);
                    break;
            }

            weaponStack.Mods = mods;
            inventory.SetSlot(weaponSlot, weaponStack);
            inventory.SetSlot(partSlot, part.WithAmount(part.Amount - 1));
            inventory.ServerMessage(partDefinition.DisplayName + " op de " + weapon.DisplayName + " gezet");
            PickupFeedbackRpc();
        }

        /// <summary>
        /// Onderdeel weer van het wapen halen (demper/red dot terug in je inventory; camo verdwijnt).
        /// Wordt aangeroepen vanuit het inventory-menu.
        /// </summary>
        public void RequestDetach(int weaponSlot, AttachmentKind kind)
        {
            DetachRpc((byte)weaponSlot, (byte)kind);
        }

        [Rpc(SendTo.Server)]
        private void DetachRpc(byte weaponSlot, byte kind, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || health.IsDead || weaponSlot >= inventory.SlotCount)
            {
                return;
            }

            ItemStack weaponStack = inventory.GetSlot(weaponSlot);
            if (weaponStack.Definition == null || !weaponStack.Definition.IsWeapon)
            {
                return;
            }

            ushort mods = weaponStack.Mods;
            AttachmentKind which = (AttachmentKind)kind;
            ItemDefinition returned = null;
            if (which == AttachmentKind.Demper && WeaponMods.HasSuppressor(mods))
            {
                mods = (ushort)(mods & ~WeaponMods.SuppressorBit);
                returned = ItemDatabase.FindAttachment(AttachmentKind.Demper, 0);
            }
            else if (which == AttachmentKind.Scope && WeaponMods.HasScope(mods))
            {
                mods = (ushort)(mods & ~WeaponMods.ScopeBit);
                returned = ItemDatabase.FindAttachment(AttachmentKind.Scope, 0);
            }
            else if (which == AttachmentKind.RedDot && WeaponMods.HasRedDot(mods))
            {
                mods = (ushort)(mods & ~WeaponMods.RedDotBit);
                returned = ItemDatabase.FindAttachment(AttachmentKind.RedDot, 0);
            }
            else if (which == AttachmentKind.Camo && WeaponMods.Camo(mods) > 0)
            {
                mods = WeaponMods.WithCamo(mods, 0);
            }
            else
            {
                return;
            }

            if (returned != null && inventory.ServerAdd(returned.Create(1)) > 0)
            {
                inventory.ServerMessage("Geen ruimte in je inventory");
                return;
            }

            weaponStack.Mods = mods;
            inventory.SetSlot(weaponSlot, weaponStack);
        }

        private void ServerStartFill(int magazineSlot, ushort ammoId)
        {
            ItemStack magazine = inventory.GetSlot(magazineSlot);
            ItemDefinition definition = magazine.Definition;
            if (definition == null || !definition.IsMagazine)
            {
                return;
            }

            if (magazine.Data >= definition.MagazineCapacity)
            {
                inventory.ServerMessage("Magazijn is al vol");
                return;
            }

            serverFillAmmo = ammoId;
            serverFillMagazine = magazine.Id;
            fill.Value = new MagazineFill
            {
                Slot = (byte)(magazineSlot + 1),
                RoundStart = NetworkManager.ServerTime.Time,
                RoundTime = FillRoundTime
            };
        }

        private void ServerStopFill()
        {
            if (fill.Value.Slot != 0)
            {
                fill.Value = default;
            }
        }

        private void ServerFillTick()
        {
            MagazineFill current = fill.Value;
            if (current.Slot == 0)
            {
                return;
            }

            double now = NetworkManager.ServerTime.Time;
            if (now < current.RoundStart + current.RoundTime)
            {
                return;
            }

            int slot = current.Slot - 1;
            ItemStack magazine = inventory.GetSlot(slot);
            ItemDefinition definition = magazine.Definition;
            bool sprinting = controller.Motor != null && controller.Motor.IsSprinting;
            if (definition == null || magazine.Id != serverFillMagazine || !definition.IsMagazine || magazine.Data >= definition.MagazineCapacity || health.IsDead || sprinting)
            {
                ServerStopFill();
                return;
            }

            if (inventory.CountItem(serverFillAmmo) <= 0 || !inventory.ServerRemove(serverFillAmmo, 1))
            {
                inventory.ServerMessage("Geen munitie meer");
                ServerStopFill();
                return;
            }

            magazine = inventory.GetSlot(slot);
            magazine.Data = (ushort)(magazine.Data + 1);
            inventory.SetSlot(slot, magazine);
            FillSoundRpc();
            if (magazine.Data >= definition.MagazineCapacity)
            {
                inventory.ServerMessage("Magazijn vol");
                ServerStopFill();
                return;
            }

            if (inventory.CountItem(serverFillAmmo) <= 0)
            {
                inventory.ServerMessage("Geen munitie meer");
                ServerStopFill();
                return;
            }

            current.RoundStart = now;
            fill.Value = current;
        }

        /// <summary>Magazijn leeghalen: de kogels gaan terug op de stapel (wat niet past gaat de tas in).</summary>
        private void ServerUnload(int magazineSlot, int ammoSlot)
        {
            ItemStack magazine = inventory.GetSlot(magazineSlot);
            ItemStack ammo = inventory.GetSlot(ammoSlot);
            ItemDefinition ammoDefinition = ammo.Definition;
            int rounds = magazine.Data;
            if (rounds <= 0 || ammoDefinition == null)
            {
                return;
            }

            if (FillSlot == magazineSlot)
            {
                ServerStopFill();
            }

            magazine.Data = 0;
            inventory.SetSlot(magazineSlot, magazine);
            int onStack = Mathf.Min(rounds, Mathf.Max(0, ammoDefinition.MaxStack - ammo.Amount));
            if (onStack > 0)
            {
                inventory.SetSlot(ammoSlot, ammo.WithAmount(ammo.Amount + onStack));
            }

            for (int left = rounds - onStack; left > 0;)
            {
                int part = Mathf.Min(left, Mathf.Max(1, ammoDefinition.MaxStack));
                inventory.ServerAddOrDrop(ammoDefinition.Create(part));
                left -= part;
            }
        }

        public void ServerResetState()
        {
            if (IsServer)
            {
                ServerStopFill();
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
