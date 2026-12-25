using System.Collections.Generic;
using Sweep.Building;
using Sweep.Items;
using Sweep.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Sweep.Combat
{
    /// <summary>Wat clients van een bewaker nodig hebben; de rest (denken, richten, health) blijft op de server.</summary>
    public struct GuardState : INetworkSerializeByMemcpy
    {
        public Vector3 Position;
        public float Yaw;
        public float Pitch;
        public bool Crouched;
        public bool Reloading;
    }

    /// <summary>
    /// Bewaker (NPC). De server laat hem lopen, kijken, luisteren en schieten; clients zien alleen stand en schoten.
    /// Loopt een route, onderzoekt geluid en alarm, vecht als hij iemand ziet en zoekt daarna nog even door.
    /// </summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class GuardNpc : NetworkBehaviour
    {
        public enum Mood { Patrol, Investigate, Combat, Search }

        public const float MaxHealth = 110f;
        public const string DeathCause = "is neergeschoten door een bewaker";

        private const float DamageScale = 0.3f;     // een bewaker schiet zachter dan een speler: je krijgt tijd om te reageren
        private const float ViewDistance = 48f;
        private const float NightViewDistance = 30f;
        private const float WalkSpeed = 1.5f;
        private const float AlertSpeed = 3.2f;
        private const float RunSpeed = 4.2f;
        private const float HistoryLength = 0.6f;

        private static readonly List<GuardNpc> all = new List<GuardNpc>();
        public static IReadOnlyList<GuardNpc> All => all;

        // Wie in uniform rondloopt valt pas van dichtbij op, tot hij schiet of een bewaker raakt.
        private const float DisguiseDistance = 4f;
        private static readonly Dictionary<PlayerHealth, float> exposedUntil = new Dictionary<PlayerHealth, float>();

        /// <summary>Testhulp: bewakers zien en horen niemand.</summary>
        public static bool Blind;

        /// <summary>Testhulp: doe alsof er niemand in de buurt is.</summary>
        public static bool ForceSleep;

        private bool asleep;

        [SerializeField] private WeaponDefinition weapon;
        [SerializeField] private Transform bodyRoot;
        [SerializeField] private CharacterBodyAnimator bodyAnimator;
        [SerializeField] private BodyWeapon bodyWeapon;
        [SerializeField] private FootstepAudio footsteps;
        [SerializeField] private AudioSource shotSource;
        [SerializeField] private AudioSource voiceSource;
        [SerializeField] private ItemDefinition[] wear;

        private readonly NetworkVariable<GuardState> state = new NetworkVariable<GuardState>();

        private struct Sample
        {
            public float Time;
            public Vector3 Position;
            public float Yaw;
            public float Crouch;
        }

        // server
        private readonly List<Sample> history = new List<Sample>();
        private readonly List<GameObject> wearVisuals = new List<GameObject>();
        private NavMeshAgent agent;
        private Vector3[] route = new Vector3[0];
        private int routeIndex;
        private bool carriesCard;
        private float health = MaxHealth;
        private bool dead;
        private Mood mood = Mood.Patrol;
        private PlayerHealth target;
        private bool targetVisible;
        private float suspicion;
        private float lastSeenTime = -100f;
        private Vector3 lastSeen;
        private float nextThink;
        private float nextSend;
        private float waitUntil;
        private float searchUntil;
        private float nextShot;
        private int burstLeft;
        private bool firstBurst;
        private int magazine;
        private float reloadUntil;
        private float nextMove;
        private bool crouch;
        private float yaw;
        private float pitch;
        private float lookYaw;
        private float stuckTime;
        private WorldDoor waitingFor;
        private readonly Dictionary<WorldDoor, float> openedDoors = new Dictionary<WorldDoor, float>();

        // beeld
        private float shownCrouch;
        private Light torch;
        private float nextTorch;
        private Renderer torchBulb;
        private Vector3 shownVelocity;
        private Vector3 previousPosition;

        public Mood CurrentMood => mood;
        public float Health => health;
        public bool IsDead => dead;
        public bool HasTarget => targetVisible;
        public string PostName { get; private set; } = "";
        public Vector3 EyePosition => transform.position + Vector3.up * Mathf.Lerp(1.62f, 1.05f, state.Value.Crouched ? 1f : 0f);

        /// <summary>Server, voor Spawn: post, route en of deze bewaker altijd een sleutelkaart heeft.</summary>
        public void ServerSetup(string post, Vector3[] points, bool card)
        {
            PostName = post;
            route = points;
            carriesCard = card;
            yaw = transform.eulerAngles.y;
        }

        // ------------------------------------------------------------------ netwerk

        public override void OnNetworkSpawn()
        {
            all.Add(this);
            previousPosition = transform.position;
            Dress();
            BuildTorch();
            if (!IsServer)
            {
                return;
            }

            state.Value = new GuardState { Position = transform.position, Yaw = yaw };
            lookYaw = yaw;
            magazine = weapon != null ? weapon.MagazineSize : 30;
            agent = gameObject.AddComponent<NavMeshAgent>();
            agent.radius = 0.3f;
            agent.height = 1.8f;
            agent.speed = WalkSpeed;
            agent.acceleration = 12f;
            agent.angularSpeed = 0f;
            agent.stoppingDistance = 0.25f;
            agent.autoBraking = true;
            agent.updateRotation = false;
            agent.updatePosition = false;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            waitUntil = Time.time + Random.Range(0f, 4f);
        }

        public override void OnNetworkDespawn()
        {
            all.Remove(this);
            WearVisuals.Clear(wearVisuals);
        }

        private void Dress()
        {
            Animator animator = bodyRoot != null ? bodyRoot.GetComponentInChildren<Animator>(true) : null;
            if (animator == null || wear == null)
            {
                return;
            }

            foreach (ItemDefinition item in wear)
            {
                GameObject visual = WearVisuals.Attach(animator, item, ShadowCastingMode.On);
                if (visual != null)
                {
                    wearVisuals.Add(visual);
                }
            }
        }

        // Lamp onder de loop: 's nachts en in de kelder zie je een bewaker zo aankomen.
        private void BuildTorch()
        {
            GameObject lamp = new GameObject("Lamp");
            lamp.transform.SetParent(bodyWeapon.transform, false);
            lamp.transform.localPosition = new Vector3(0.12f, -0.1f, 0.75f);
            lamp.transform.localRotation = Quaternion.Euler(3f, 0f, 0f);
            torch = lamp.AddComponent<Light>();
            torch.type = LightType.Spot;
            torch.range = 24f;
            torch.spotAngle = 52f;
            torch.innerSpotAngle = 18f;
            torch.intensity = 110f;
            torch.color = new Color(1f, 0.95f, 0.84f);
            torch.shadows = LightShadows.None;
            torch.enabled = false;

            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "Lampglas";
            Destroy(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(lamp.transform, false);
            bulb.transform.localScale = Vector3.one * 0.045f;
            torchBulb = bulb.GetComponent<Renderer>();
            torchBulb.sharedMaterial = Sweep.WorldGen.BlackwaterSite.Glow(torch.color, 14f);
            torchBulb.shadowCastingMode = ShadowCastingMode.Off;
            torchBulb.enabled = false;
        }

        private void UpdateTorch(Camera view, bool near)
        {
            if (Time.time < nextTorch)
            {
                return;
            }

            nextTorch = Time.time + 0.4f;
            Light sun = RenderSettings.sun;
            Sweep.WorldGen.BlackwaterSite site = Sweep.WorldGen.BlackwaterSite.Instance;
            bool below = site != null && transform.position.y < site.transform.position.y - 1.5f;
            float distance = view != null ? (view.transform.position - transform.position).magnitude : 0f;
            torch.enabled = near && distance < 90f && (below || sun == null || sun.intensity < 0.75f);
            torchBulb.enabled = torch.enabled;
            // Schaduw alleen dichtbij: anders schijnt de lamp door de muur, en verderop zie je dat toch niet.
            torch.shadows = distance < 14f ? LightShadows.Hard : LightShadows.None;
        }

        private void Update()
        {
            if (!IsSpawned)
            {
                return;
            }

            if (IsServer && !dead)
            {
                ServerTick();
            }

            Show();
        }

        // ------------------------------------------------------------------ beeld (iedereen)

        private void Show()
        {
            GuardState now = state.Value;
            float deltaTime = Time.deltaTime;
            if (!IsServer)
            {
                Vector3 gap = now.Position - transform.position;
                transform.position = gap.sqrMagnitude > 9f ? now.Position : Vector3.Lerp(transform.position, now.Position, 1f - Mathf.Exp(-12f * deltaTime));
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, now.Yaw, 0f), 1f - Mathf.Exp(-14f * deltaTime));
            }

            Camera view = Camera.main;
            bool near = view == null || (view.transform.position - transform.position).sqrMagnitude < 160f * 160f;
            if (bodyRoot.gameObject.activeSelf != near)
            {
                bodyRoot.gameObject.SetActive(near);
            }

            UpdateTorch(view, near);
            Vector3 velocity = deltaTime > 0.0001f ? (transform.position - previousPosition) / deltaTime : Vector3.zero;
            previousPosition = transform.position;
            velocity.y = 0f;
            shownVelocity = Vector3.Lerp(shownVelocity, Vector3.ClampMagnitude(velocity, 6f), 1f - Mathf.Exp(-10f * deltaTime));
            shownCrouch = Mathf.MoveTowards(shownCrouch, now.Crouched ? 1f : 0f, deltaTime * 4f);
            if (!near)
            {
                return;
            }

            bodyAnimator.Tick(transform.InverseTransformDirection(shownVelocity), true, shownCrouch, now.Pitch, WalkSpeed, deltaTime);
            footsteps.Tick(shownVelocity, true, shownVelocity.magnitude > 3.6f, shownCrouch, deltaTime);
            bodyWeapon.SetWeapon(weapon);
            bodyWeapon.Tick(now.Pitch, shownCrouch, now.Reloading);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void ShotRpc(Vector3 origin, Vector3 direction)
        {
            Vector3 start = origin + direction * 0.6f;
            if (bodyWeapon.CurrentVisual != null && bodyWeapon.CurrentVisual.Muzzle != null && bodyRoot.gameObject.activeInHierarchy)
            {
                start = bodyWeapon.CurrentVisual.Muzzle.position;
                bodyWeapon.CurrentVisual.Flash();
                bodyWeapon.Kick();
            }

            AudioClip clip = weapon.RandomFireSound();
            if (clip != null)
            {
                shotSource.pitch = Random.Range(0.95f, 1.03f);
                shotSource.PlayOneShot(clip, Sweep.Core.SweepSounds.EffectsLevel);
            }

            CombatEffects.SpawnTracer(start, direction * weapon.MuzzleVelocity, weapon.Drag, weapon.MaxLifetime);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void RadioRpc(byte kind)
        {
            AudioClip clip = Resources.Load<AudioClip>("Sweep/Blackwater/" + (kind == 1 ? "radio_alarm" : "radio_kort"));
            if (clip != null)
            {
                voiceSource.pitch = Random.Range(0.92f, 1.08f);
                voiceSource.PlayOneShot(clip, 0.8f * Sweep.Core.SweepSounds.EffectsLevel);
            }
        }

        // ------------------------------------------------------------------ geraakt worden (server)

        /// <summary>Kogel tegen deze bewaker, op het moment dat de schutter hem zag.</summary>
        public bool ServerIntersect(Vector3 start, Vector3 end, float time, out float fraction, out HitZone zone)
        {
            fraction = 1f;
            zone = HitZone.Body;
            if (dead)
            {
                return false;
            }

            Sample sample = new Sample { Position = transform.position, Yaw = yaw, Crouch = crouch ? 1f : 0f };
            for (int i = history.Count - 1; i >= 0; i--)
            {
                sample = history[i];
                if (sample.Time <= time)
                {
                    break;
                }
            }

            return Hitboxes.Intersect(start, end, sample.Position, sample.Crouch, sample.Yaw, out fraction, out zone);
        }

        public bool ServerDamage(float amount, PlayerHealth attacker)
        {
            if (!IsServer || dead || amount <= 0f)
            {
                return false;
            }

            health -= amount;
            if (attacker != null && !Blind)
            {
                // Je voelt waar het vandaan komt.
                Expose(attacker, 180f);
                lastSeen = attacker.transform.position;
                if (mood != Mood.Combat)
                {
                    target = attacker;
                    suspicion = 1f;
                    lastSeenTime = Time.time;
                    firstBurst = true;
                    StartSearch(lastSeen, true);
                }
            }

            if (health > 0f)
            {
                return false;
            }

            ServerDie();
            return true;
        }

        private void ServerDie()
        {
            dead = true;
            foreach (WorldDoor door in openedDoors.Keys)
            {
                if (door != null && door.Lock != WorldDoor.LockKind.None)
                {
                    door.ServerSetOpen(false);
                }
            }

            if (WorldLoot.Instance != null)
            {
                WorldLoot.Instance.SpawnCorpse(transform.position, transform.rotation, "bewaker", RollLoot(), true);
            }

            NetworkObject.Despawn(true);
        }

        private List<ItemStack> RollLoot()
        {
            List<ItemStack> items = new List<ItemStack>();
            void Add(string key, int amount, float chance)
            {
                ItemDefinition item = Random.value < chance ? ItemDatabase.Find(key) : null;
                if (item != null)
                {
                    items.Add(item.Create(amount));
                }
            }

            ItemDefinition magazineItem = weapon != null ? ItemDatabase.DefaultMagazine(weapon) : null;
            ItemDefinition weaponItem = weapon != null ? ItemDatabase.ForWeapon(weapon) : null;
            if (weaponItem != null && magazineItem != null && Random.value < 0.35f)
            {
                // Afgeragd dienstwapen, met wat er nog in zit.
                ItemStack rifle = weaponItem.Create(1);
                rifle.Data = WeaponLoad.Pack(magazineItem.Id, magazine);
                rifle.Fresh = (ushort)Random.Range(250, 600);
                items.Add(rifle);
            }
            else if (magazineItem != null)
            {
                ItemStack spare = magazineItem.Create(1);
                spare.Data = (ushort)Mathf.Max(1, magazine);
                items.Add(spare);
            }

            Add("munitie_762", Random.Range(8, 25), 0.8f);
            Add("verband", Random.Range(1, 3), 0.45f);
            Add("blik_voedsel", 1, 0.3f);
            Add("fles_water", 1, 0.3f);
            Add("zaklamp", 1, 0.12f);
            Add("uniform", 1, 0.3f);
            Add(Sweep.WorldGen.BlackwaterSite.CardKey, 1, carriesCard ? 1f : 0.06f);
            return items;
        }

        // ------------------------------------------------------------------ geluid en alarm (server)

        /// <summary>Een schot of ander hard geluid. Verdiepingen dempen sterk.</summary>
        public static void ServerNoise(Vector3 position, float radius, PlayerHealth source = null)
        {
            if (Blind)
            {
                return;
            }

            foreach (GuardNpc guard in all)
            {
                if (!guard.IsServer || guard.dead)
                {
                    continue;
                }

                Vector3 offset = position - guard.transform.position;
                offset.y *= 3f;
                float distance = offset.magnitude;
                if (distance > radius || guard.targetVisible)
                {
                    continue;
                }

                Expose(source, 90f);
                // Hoe verder weg, hoe slechter hij weet waar het was.
                Vector2 miss = Random.insideUnitCircle * distance * 0.12f;
                guard.StartInvestigate(position + new Vector3(miss.x, 0f, miss.y), 0);
            }
        }

        private static void Expose(PlayerHealth player, float seconds)
        {
            if (player != null)
            {
                exposedUntil[player] = Time.time + seconds;
            }
        }

        /// <summary>Testhulp: niemand staat nog bekend als indringer.</summary>
        public static void ForgetAll()
        {
            exposedUntil.Clear();
        }

        private static bool Disguised(PlayerHealth player)
        {
            return player.TryGetComponent(out PlayerAppearance appearance) && appearance.WearsUniform
                && !(exposedUntil.TryGetValue(player, out float until) && Time.time < until);
        }

        /// <summary>Server: het alarm gaat af, iedereen naar deze plek.</summary>
        public void ServerAlarm(Vector3 position)
        {
            if (IsServer && !dead && !targetVisible)
            {
                StartInvestigate(position, 1);
            }
        }

        private void StartInvestigate(Vector3 position, byte radio)
        {
            if (mood == Mood.Patrol)
            {
                RadioRpc(radio);
            }

            mood = Mood.Investigate;
            crouch = false;
            lastSeen = position;
            searchUntil = Time.time + 70f;
            GoTo(position, AlertSpeed, 4f);
        }

        private void StartSearch(Vector3 position, bool run)
        {
            if (mood == Mood.Patrol)
            {
                RadioRpc(0);
            }

            mood = Mood.Search;
            crouch = false;
            searchUntil = Time.time + Random.Range(18f, 28f);
            GoTo(position, run ? RunSpeed : AlertSpeed, 3f);
        }

        // ------------------------------------------------------------------ denken (server)

        private void ServerTick()
        {
            if (agent == null || !agent.isOnNavMesh)
            {
                if (agent != null && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 4f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }

                return;
            }

            float deltaTime = Time.deltaTime;
            if (Time.time >= nextThink)
            {
                nextThink = Time.time + 0.1f;
                if (Sleep())
                {
                    asleep = true;
                    agent.isStopped = true;
                    nextThink = Time.time + 1f;
                }
                else
                {
                    if (asleep)
                    {
                        // Wakker: verder met de route (tenzij hij nog op een deur stond te wachten).
                        asleep = false;
                        agent.isStopped = waitingFor != null;
                    }

                    Look(0.1f);
                    Doors();
                    Decide();
                }
            }

            Move(deltaTime);
            Shoot();
            Record();
            Send();
        }

        // Niemand in de buurt: stil blijven staan, dat scheelt rekenwerk.
        private bool Sleep()
        {
            if (mood != Mood.Patrol)
            {
                return false;
            }

            if (ForceSleep)
            {
                return true;
            }

            foreach (PlayerHealth player in PlayerHealth.All)
            {
                if ((player.transform.position - transform.position).sqrMagnitude < 170f * 170f)
                {
                    return false;
                }
            }

            return true;
        }

        private void Look(float interval)
        {
            PlayerHealth best = null;
            float bestDistance = float.MaxValue;
            bool alert = mood != Mood.Patrol;
            Light sun = RenderSettings.sun;
            float range = sun == null || sun.intensity < 0.75f ? NightViewDistance : ViewDistance;
            Vector3 eye = EyePosition;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            if (!Blind)
            {
                foreach (PlayerHealth player in PlayerHealth.All)
                {
                    if (player == null || !player.IsSpawned || player.IsDead)
                    {
                        continue;
                    }

                    PlayerController controller = player.GetComponent<PlayerController>();
                    if (controller != null && controller.IsNoclip)
                    {
                        continue;
                    }

                    Vector3 offset = player.transform.position - transform.position;
                    float distance = offset.magnitude;
                    float reach = targetVisible && player == target ? range * 1.4f : range;
                    if (distance > reach || distance >= bestDistance)
                    {
                        continue;
                    }

                    if (!(targetVisible && player == target) && distance > DisguiseDistance && Disguised(player))
                    {
                        continue;
                    }

                    float angle = Vector3.Angle(forward, new Vector3(offset.x, 0f, offset.z));
                    bool close = distance < 2.2f && Mathf.Abs(offset.y) < 1.5f;
                    if (!close && angle > (alert ? 85f : 60f))
                    {
                        continue;
                    }

                    if (CanSee(eye, player, controller))
                    {
                        best = player;
                        bestDistance = distance;
                    }
                }
            }

            if (best == null)
            {
                suspicion = Mathf.Max(0f, suspicion - interval * 0.4f);
                if (targetVisible && Time.time - lastSeenTime > 0.5f)
                {
                    targetVisible = false;
                    StartSearch(lastSeen, true);
                }

                return;
            }

            PlayerController seen = best.GetComponent<PlayerController>();
            bool low = seen != null && seen.Motor.CrouchBlend > 0.5f;
            float seconds = (0.25f + 1.5f * bestDistance / range) * (low ? 1.7f : 1f) * (alert ? 0.45f : 1f) * (Disguised(best) ? 8f : 1f);
            suspicion = Mathf.Min(1f, suspicion + interval / seconds);
            if (suspicion < 1f)
            {
                // Hij ziet iets bewegen: kijkt die kant op.
                lookYaw = YawTo(best.transform.position);
                return;
            }

            if (!targetVisible)
            {
                firstBurst = true;
                burstLeft = 0;
                nextShot = Time.time + Random.Range(0.6f, 1.05f);
                nextMove = Time.time + 1f;
                RadioRpc(0);
                CallHelp(best.transform.position);
            }

            target = best;
            targetVisible = true;
            mood = Mood.Combat;
            lastSeen = best.transform.position;
            lastSeenTime = Time.time;
            Expose(best, 60f);
        }

        private void CallHelp(Vector3 position)
        {
            foreach (GuardNpc guard in all)
            {
                Vector3 offset = guard.transform.position - transform.position;
                offset.y *= 3f;
                if (guard != this && !guard.dead && !guard.targetVisible && offset.sqrMagnitude < 30f * 30f)
                {
                    guard.StartInvestigate(position, 0);
                }
            }
        }

        private static bool CanSee(Vector3 eye, PlayerHealth player, PlayerController controller)
        {
            float scale = controller != null ? Mathf.Lerp(1f, 0.64f, controller.Motor.CrouchBlend) : 1f;
            foreach (float height in new[] { 1.6f, 1.1f })
            {
                Vector3 point = player.transform.position + Vector3.up * (height * scale);
                if (!Physics.Linecast(eye, point, ServerBallistics.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    return true;
                }
            }

            return false;
        }

        private void Decide()
        {
            if (mood == Mood.Combat)
            {
                Fight();
                return;
            }

            bool arrived = !agent.pathPending && (agent.remainingDistance < 0.6f || !agent.hasPath);
            if (mood == Mood.Patrol)
            {
                if (!arrived || route.Length == 0)
                {
                    return;
                }

                if (waitUntil < 0f)
                {
                    waitUntil = Time.time + Random.Range(4f, 11f);
                    lookYaw = yaw + Random.Range(-70f, 70f);
                    return;
                }

                if (Time.time < waitUntil)
                {
                    if (Random.value < 0.03f)
                    {
                        lookYaw = yaw + Random.Range(-90f, 90f);
                    }

                    return;
                }

                waitUntil = -1f;
                routeIndex = (routeIndex + 1) % route.Length;
                GoTo(route[routeIndex], WalkSpeed, 2f);
                return;
            }

            // Onderzoeken en zoeken: aankomen, rondkijken, nog een paar plekken in de buurt, dan terug naar de route.
            if (Time.time > searchUntil)
            {
                mood = Mood.Patrol;
                suspicion = 0f;
                target = null;
                waitUntil = -1f;
                GoTo(route.Length > 0 ? route[routeIndex] : transform.position, WalkSpeed, 2f);
                return;
            }

            if (!arrived)
            {
                return;
            }

            if (mood == Mood.Investigate)
            {
                mood = Mood.Search;
                searchUntil = Time.time + Random.Range(16f, 26f);
                nextMove = Time.time + 2.5f;
                return;
            }

            if (Time.time > nextMove)
            {
                nextMove = Time.time + Random.Range(3f, 6f);
                Vector2 around = Random.insideUnitCircle * 9f;
                GoTo(lastSeen + new Vector3(around.x, 0f, around.y), AlertSpeed * 0.8f, 3f);
            }
            else if (Random.value < 0.12f)
            {
                lookYaw = yaw + Random.Range(-110f, 110f);
            }
        }

        private void Fight()
        {
            if (target == null || Time.time < nextMove)
            {
                return;
            }

            nextMove = Time.time + Random.Range(1.8f, 3.6f);
            float distance = Vector3.Distance(transform.position, target.transform.position);
            crouch = false;
            if (distance > 26f)
            {
                GoTo(Vector3.Lerp(transform.position, target.transform.position, 0.35f), AlertSpeed, 3f);
                return;
            }

            if (Random.value < 0.4f)
            {
                agent.ResetPath();
                crouch = distance > 8f && Random.value < 0.6f && CrouchedLine();
                return;
            }

            // Opzij, naar een plek waar hij zijn doel nog ziet.
            Vector3 side = Vector3.Cross(Vector3.up, target.transform.position - transform.position).normalized;
            for (int i = 0; i < 5; i++)
            {
                Vector3 spot = transform.position + side * (Random.Range(2f, 4.5f) * (Random.value < 0.5f ? -1f : 1f));
                if (distance < 5f)
                {
                    spot -= (target.transform.position - transform.position).normalized * 2.5f;
                }

                if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 1.2f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - transform.position.y) < 1f
                    && !Physics.Linecast(hit.position + Vector3.up * 1.6f, target.transform.position + Vector3.up * 1.2f, ServerBallistics.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    GoTo(hit.position, AlertSpeed * 0.8f, 0.5f);
                    return;
                }
            }
        }

        private bool CrouchedLine()
        {
            return !Physics.Linecast(transform.position + Vector3.up * 1.05f, target.transform.position + Vector3.up * 1.2f, ServerBallistics.WorldMask, QueryTriggerInteraction.Ignore);
        }

        private void GoTo(Vector3 position, float speed, float reach)
        {
            if (agent == null || !agent.isOnNavMesh)
            {
                return;
            }

            agent.speed = speed;
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, reach, NavMesh.AllAreas))
            {
                agent.isStopped = false;
                agent.SetDestination(hit.position);
            }
        }

        // ------------------------------------------------------------------ lopen (server)

        private void Move(float deltaTime)
        {
            Vector3 next = agent.nextPosition;
            // Het navmesh is op 10 cm nauwkeurig; de voeten horen precies op de vloer.
            if (Physics.Raycast(next + Vector3.up * 0.7f, Vector3.down, out RaycastHit floor, 1.3f, ServerBallistics.WorldMask, QueryTriggerInteraction.Ignore))
            {
                next.y = Mathf.Lerp(transform.position.y, floor.point.y, Mathf.Abs(transform.position.y - floor.point.y) > 1f ? 1f : 1f - Mathf.Exp(-18f * deltaTime));
            }

            Vector3 velocity = agent.velocity;
            transform.position = next;

            float wanted = lookYaw;
            float wantedPitch = 0f;
            if (targetVisible && target != null)
            {
                wanted = YawTo(target.transform.position);
                Vector3 aim = AimPoint() - EyePosition;
                wantedPitch = -Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg;
            }
            else if (velocity.sqrMagnitude > 0.2f)
            {
                wanted = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
                lookYaw = wanted;
            }

            yaw = Mathf.MoveTowardsAngle(yaw, wanted, deltaTime * (mood == Mood.Patrol ? 170f : 400f));
            pitch = Mathf.MoveTowards(pitch, wantedPitch, deltaTime * 160f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // Vastgelopen (kist op de route, afgesloten hoek): volgende punt.
            if (agent.hasPath && !agent.isStopped && agent.remainingDistance > 0.8f && velocity.sqrMagnitude < 0.04f)
            {
                stuckTime += deltaTime;
                if (stuckTime > 3f)
                {
                    stuckTime = 0f;
                    agent.ResetPath();
                }
            }
            else
            {
                stuckTime = 0f;
            }
        }

        // Deuren op de route opendoen, even wachten tot het blad opzij is, en achter zich weer dicht.
        private void Doors()
        {
            if (waitingFor != null)
            {
                DoorLeaf leaf = waitingFor.Leaf;
                if (leaf == null || !waitingFor.IsOpen || leaf.Progress > 0.7f)
                {
                    waitingFor = null;
                    agent.isStopped = false;
                }
            }
            else if (agent.hasPath && !agent.isStopped)
            {
                Vector3 ahead = agent.steeringTarget - transform.position;
                ahead.y = 0f;
                Vector3 direction = agent.velocity.sqrMagnitude > 0.05f ? agent.velocity.normalized : ahead.normalized;
                foreach (WorldDoor door in Sweep.WorldGen.BlackwaterGuards.Doors)
                {
                    if (door == null || door.IsOpen)
                    {
                        continue;
                    }

                    Vector3 offset = door.Centre - transform.position;
                    if (Mathf.Abs(offset.y) > 1.2f)
                    {
                        continue;
                    }

                    offset.y = 0f;
                    if (offset.sqrMagnitude < 1.9f * 1.9f && Vector3.Dot(offset.normalized, direction) > 0.55f)
                    {
                        door.ServerSetOpen(true);
                        openedDoors[door] = Time.time;
                        waitingFor = door;
                        agent.isStopped = true;
                        break;
                    }
                }
            }

            WorldDoor closing = null;
            foreach (KeyValuePair<WorldDoor, float> pair in openedDoors)
            {
                if (pair.Key == null || !pair.Key.IsOpen || (Time.time - pair.Value > 3f && (pair.Key.Centre - transform.position).sqrMagnitude > 2.6f * 2.6f))
                {
                    closing = pair.Key;
                    break;
                }
            }

            if (!ReferenceEquals(closing, null))
            {
                if (closing != null && closing.IsOpen && mood != Mood.Combat)
                {
                    closing.ServerSetOpen(false);
                }

                openedDoors.Remove(closing);
            }
        }

        // ------------------------------------------------------------------ schieten (server)

        private Vector3 AimPoint()
        {
            PlayerController controller = target.GetComponent<PlayerController>();
            float scale = controller != null ? Mathf.Lerp(1f, 0.64f, controller.Motor.CrouchBlend) : 1f;
            return target.transform.position + Vector3.up * (1.25f * scale);
        }

        private void Shoot()
        {
            if (weapon == null || Time.time < reloadUntil)
            {
                return;
            }

            if (reloadUntil > 0f)
            {
                reloadUntil = 0f;
                magazine = weapon.MagazineSize;
            }

            if (magazine <= 0 || (!targetVisible && magazine < 10 && mood != Mood.Patrol))
            {
                reloadUntil = Time.time + weapon.ReloadEmptyTime;
                return;
            }

            if (!targetVisible || target == null || target.IsDead || waitingFor != null || Time.time < nextShot || Time.time - lastSeenTime > 0.35f)
            {
                return;
            }

            Vector3 eye = EyePosition;
            Vector3 direction = AimPoint() - eye;
            float distance = direction.magnitude;
            if (distance < 0.1f || Mathf.Abs(Mathf.DeltaAngle(yaw, YawTo(target.transform.position))) > 7f)
            {
                return;
            }

            if (burstLeft <= 0)
            {
                burstLeft = distance > 22f ? Random.Range(1, 4) : Random.Range(3, 6);
            }

            PlayerController controller = target.GetComponent<PlayerController>();
            float targetSpeed = controller != null ? controller.Motor.HorizontalVelocity.magnitude : 0f;
            float spread = 2.1f + targetSpeed * 0.35f + agent.velocity.magnitude * 0.3f + (firstBurst ? 2.6f : 0f) + (crouch ? -0.4f : 0f);
            Vector2 random = Random.insideUnitCircle * Mathf.Tan(spread * Mathf.Deg2Rad);
            direction = Quaternion.LookRotation(direction) * new Vector3(random.x, random.y, 1f).normalized;

            magazine--;
            burstLeft--;
            nextShot = Time.time + weapon.FireInterval * 1.25f;
            if (burstLeft <= 0)
            {
                firstBurst = false;
                nextShot = Time.time + Random.Range(0.7f, 1.5f);
            }

            if (ServerBallistics.Instance != null)
            {
                ServerBallistics.Instance.Fire(this, weapon, eye, direction, DamageScale);
            }

            ShotRpc(eye, direction);
        }

        // ------------------------------------------------------------------ klein spul

        private float YawTo(Vector3 position)
        {
            Vector3 offset = position - transform.position;
            return Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
        }

        private void Record()
        {
            history.Add(new Sample { Time = Time.time, Position = transform.position, Yaw = yaw, Crouch = crouch ? 1f : 0f });
            while (history.Count > 2 && Time.time - history[0].Time > HistoryLength)
            {
                history.RemoveAt(0);
            }
        }

        private void Send()
        {
            if (Time.time < nextSend)
            {
                return;
            }

            GuardState old = state.Value;
            GuardState now = new GuardState { Position = transform.position, Yaw = yaw, Pitch = pitch, Crouched = crouch, Reloading = Time.time < reloadUntil };
            if ((old.Position - now.Position).sqrMagnitude < 0.0004f && Mathf.Abs(Mathf.DeltaAngle(old.Yaw, now.Yaw)) < 1f
                && Mathf.Abs(old.Pitch - now.Pitch) < 1f && old.Crouched == now.Crouched && old.Reloading == now.Reloading)
            {
                return;
            }

            nextSend = Time.time + 0.066f;
            state.Value = now;
        }

        // ------------------------------------------------------------------ testhulp

        public string Describe()
        {
            return PostName + ": " + mood + ", " + Mathf.CeilToInt(health) + " hp, " + magazine + " kogels" + (targetVisible ? ", ziet iemand" : "") + ", plek " + transform.position.ToString("0.0");
        }
    }
}
