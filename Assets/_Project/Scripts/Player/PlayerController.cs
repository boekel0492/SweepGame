using System.Collections.Generic;
using Sweep.Combat;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sweep.Player
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    [RequireComponent(typeof(PlayerMotor))]
    [RequireComponent(typeof(FirstPersonLook))]
    [RequireComponent(typeof(LocalPlayerInput))]
    public sealed class PlayerController : NetworkBehaviour
    {
        private const int MaxPendingInputs = 256;
        private const float MaxInputDelta = 0.1f;
        private const float MaxTimeBudget = 0.5f;
        private const float InterpolationDelay = 0.1f;
        private const float MaxPitch = 89f;

        private struct Snapshot
        {
            public float Time;
            public PlayerNetState State;
        }

        [SerializeField] private ViewmodelAnimator viewmodel;
        [SerializeField] private CharacterBodyAnimator body;
        [SerializeField] private FootstepAudio footsteps;
        [SerializeField] private Transform bodyRoot;
        [SerializeField] private GameObject cameraRoot;
        [SerializeField] private AudioSource footstepSource;

        private readonly NetworkVariable<PlayerNetState> netState = new NetworkVariable<PlayerNetState>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> noclip = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly List<PlayerInputMessage> pendingInputs = new List<PlayerInputMessage>();
        private readonly List<Snapshot> snapshots = new List<Snapshot>();

        private PlayerMotor motor;
        private FirstPersonLook look;
        private LocalPlayerInput input;
        private PlayerHealth health;
        private PlayerWeapons weapons;
        private uint sequence;
        private uint lastProcessed;
        private float timeBudget = 0.25f;
        private float pitch;
        private Vector2 lastLook;
        private PlayerNetState proxyState;

        public static PlayerController Local { get; private set; }

        public PlayerMotor Motor => motor;
        public Transform BodyRoot => bodyRoot;
        public FirstPersonLook Look => look;
        public float LookPitch => IsOwner || IsServer ? pitch : proxyState.Pitch;
        public Vector3 ServerEyePosition => transform.position + Vector3.up * motor.EyeHeight;
        public Vector3 ServerLookDirection => Quaternion.Euler(pitch, transform.eulerAngles.y, 0f) * Vector3.forward;
        public bool IsNoclip => noclip.Value;
        public LocalPlayerInput LocalInput => input;

        /// <summary>True when the player can't use items or interact (menus, console, inventory open).</summary>
        public bool InputBlocked
        {
            get => input.Blocked || input.MovementOnly;
            set => input.Blocked = value;
        }

        /// <summary>Inventory open: walking still works, looking and actions don't.</summary>
        public bool MovementOnly
        {
            get => input.MovementOnly;
            set => input.MovementOnly = value;
        }

        private void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            look = GetComponent<FirstPersonLook>();
            input = GetComponent<LocalPlayerInput>();
            health = GetComponent<PlayerHealth>();
            weapons = GetComponent<PlayerWeapons>();
            motor.Jumped += OnJumped;
            motor.Landed += OnLanded;
        }

        public override void OnDestroy()
        {
            motor.Jumped -= OnJumped;
            motor.Landed -= OnLanded;
            base.OnDestroy();
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner)
            {
                Local = this;
                cameraRoot.SetActive(true);
                SetBodyShadowsOnly(true);
            }
            else
            {
                cameraRoot.SetActive(false);
                input.Blocked = true;
                if (footstepSource != null)
                {
                    footstepSource.spatialBlend = 1f;
                    footstepSource.maxDistance = 40f;
                    footstepSource.rolloffMode = AudioRolloffMode.Linear;
                }
            }

            netState.OnValueChanged += OnStateChanged;

            if (IsServer)
            {
                WriteState();
            }
            else if (!IsOwner)
            {
                proxyState = netState.Value;
                AddSnapshot(netState.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            netState.OnValueChanged -= OnStateChanged;
            if (Local == this)
            {
                Local = null;
            }
        }

        private void Update()
        {
            if (!IsSpawned)
            {
                return;
            }

            float deltaTime = Time.deltaTime;

            bool dead = health != null && health.IsDead;
            if (IsOwner && !dead)
            {
                OwnerUpdate(deltaTime);
            }
            else if (IsServer)
            {
                timeBudget = Mathf.Min(timeBudget + deltaTime, MaxTimeBudget);
            }
            else
            {
                ProxyUpdate();
            }

            Animate(deltaTime);
        }

        private void OwnerUpdate(float deltaTime)
        {
            PlayerInputState state = input.Read();
            lastLook = state.Look;
            look.Tick(state.Look, input.FreeLookHeld, motor.EyeHeight, motor.IsSprinting, motor.HorizontalVelocity.magnitude, motor.IsGrounded && !noclip.Value, deltaTime);
            pitch = look.Pitch;

            PlayerInputMessage message = new PlayerInputMessage
            {
                Sequence = ++sequence,
                DeltaTime = Mathf.Min(deltaTime, MaxInputDelta),
                Move = state.Move,
                Yaw = look.Yaw,
                Pitch = look.Pitch,
                Buttons = PlayerInputMessage.Pack(state)
            };

            Simulate(message);

            if (IsServer)
            {
                lastProcessed = message.Sequence;
                WriteState();
                return;
            }

            pendingInputs.Add(message);
            if (pendingInputs.Count > MaxPendingInputs)
            {
                pendingInputs.RemoveAt(0);
            }

            SubmitInputRpc(message);
        }

        private void Simulate(PlayerInputMessage message)
        {
            transform.rotation = Quaternion.Euler(0f, message.Yaw, 0f);
            if (noclip.Value)
            {
                Vector3 direction = Quaternion.Euler(message.Pitch, message.Yaw, 0f) * new Vector3(message.Move.x, 0f, message.Move.y);
                motor.Fly(direction, (message.Buttons & PlayerInputMessage.SprintBit) != 0, message.DeltaTime);
                return;
            }

            motor.Tick(message.ToInputState(), message.DeltaTime);
        }

        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer)
            {
                return;
            }

            MotorState state = motor.GetState();
            state.Position = position;
            state.HorizontalVelocity = Vector3.zero;
            state.VerticalVelocity = 0f;
            state.Grounded = false;
            motor.SetState(state);
            WriteState();
        }

        public void ServerSetNoclip(bool enabled)
        {
            if (IsServer)
            {
                noclip.Value = enabled;
            }
        }

        [Rpc(SendTo.Server)]
        private void SubmitInputRpc(PlayerInputMessage message, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId)
            {
                return;
            }

            if (message.Sequence <= lastProcessed || !IsValid(message))
            {
                return;
            }

            if (health != null && health.IsDead)
            {
                lastProcessed = message.Sequence;
                return;
            }

            float deltaTime = Mathf.Clamp(message.DeltaTime, 0f, MaxInputDelta);
            deltaTime = Mathf.Min(deltaTime, timeBudget);
            timeBudget -= deltaTime;

            message.DeltaTime = deltaTime;
            message.Move = Vector2.ClampMagnitude(message.Move, 1f);
            message.Pitch = Mathf.Clamp(message.Pitch, -MaxPitch, MaxPitch);

            if (deltaTime > 0f)
            {
                Simulate(message);
            }

            pitch = message.Pitch;
            lastProcessed = message.Sequence;
            WriteState();
        }

        private static bool IsValid(PlayerInputMessage message)
        {
            return IsFinite(message.DeltaTime)
                && IsFinite(message.Move.x)
                && IsFinite(message.Move.y)
                && IsFinite(message.Yaw)
                && IsFinite(message.Pitch)
                && message.Move.sqrMagnitude <= 2.01f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private void WriteState()
        {
            MotorState state = motor.GetState();
            netState.Value = new PlayerNetState
            {
                Position = state.Position,
                HorizontalVelocity = state.HorizontalVelocity,
                VerticalVelocity = state.VerticalVelocity,
                Yaw = transform.eulerAngles.y,
                Pitch = pitch,
                CrouchBlend = state.CrouchBlend,
                Crouching = state.Crouching,
                Grounded = state.Grounded,
                Sprinting = state.Sprinting,
                LastSequence = lastProcessed
            };
        }

        private void OnStateChanged(PlayerNetState previous, PlayerNetState current)
        {
            if (IsServer)
            {
                return;
            }

            if (IsOwner)
            {
                Reconcile(current);
            }
            else
            {
                AddSnapshot(current);
            }
        }

        private void Reconcile(PlayerNetState server)
        {
            pendingInputs.RemoveAll(p => p.Sequence <= server.LastSequence);

            Quaternion rotation = transform.rotation;
            motor.EventsEnabled = false;
            motor.SetState(server.ToMotorState());
            for (int i = 0; i < pendingInputs.Count; i++)
            {
                Simulate(pendingInputs[i]);
            }

            motor.EventsEnabled = true;
            transform.rotation = rotation;
        }

        private void AddSnapshot(PlayerNetState state)
        {
            if (snapshots.Count > 0 && (snapshots[snapshots.Count - 1].State.Position - state.Position).sqrMagnitude > 100f)
            {
                snapshots.Clear();
            }

            snapshots.Add(new Snapshot { Time = Time.time, State = state });
            if (snapshots.Count > 32)
            {
                snapshots.RemoveAt(0);
            }
        }

        private void ProxyUpdate()
        {
            if (snapshots.Count == 0)
            {
                return;
            }

            float renderTime = Time.time - InterpolationDelay;
            Snapshot from = snapshots[0];
            Snapshot to = snapshots[snapshots.Count - 1];
            for (int i = 0; i < snapshots.Count - 1; i++)
            {
                if (snapshots[i].Time <= renderTime && snapshots[i + 1].Time >= renderTime)
                {
                    from = snapshots[i];
                    to = snapshots[i + 1];
                    break;
                }
            }

            float span = to.Time - from.Time;
            float t = span > 0.0001f ? Mathf.Clamp01((renderTime - from.Time) / span) : 1f;
            if (renderTime >= snapshots[snapshots.Count - 1].Time)
            {
                from = snapshots[snapshots.Count - 1];
                to = from;
                t = 1f;
            }

            PlayerNetState a = from.State;
            PlayerNetState b = to.State;
            transform.SetPositionAndRotation(
                Vector3.Lerp(a.Position, b.Position, t),
                Quaternion.Euler(0f, Mathf.LerpAngle(a.Yaw, b.Yaw, t), 0f));

            proxyState = b;
            proxyState.HorizontalVelocity = Vector3.Lerp(a.HorizontalVelocity, b.HorizontalVelocity, t);
            proxyState.CrouchBlend = Mathf.Lerp(a.CrouchBlend, b.CrouchBlend, t);
            proxyState.Pitch = Mathf.Lerp(a.Pitch, b.Pitch, t);
        }

        private void Animate(float deltaTime)
        {
            Vector3 velocity;
            bool grounded;
            bool sprinting;
            float crouch;
            float lookPitch;

            if (IsOwner || IsServer)
            {
                velocity = motor.HorizontalVelocity;
                grounded = motor.IsGrounded;
                sprinting = motor.IsSprinting;
                crouch = motor.CrouchBlend;
                lookPitch = pitch;
            }
            else
            {
                velocity = proxyState.HorizontalVelocity;
                grounded = proxyState.Grounded;
                sprinting = proxyState.Sprinting;
                crouch = proxyState.CrouchBlend;
                lookPitch = proxyState.Pitch;
            }

            Vector3 localVelocity = transform.InverseTransformDirection(velocity);

            if (IsOwner && viewmodel != null)
            {
                viewmodel.AimBlend = weapons != null ? weapons.AimBlend : 0f;
                viewmodel.Tick(lastLook, localVelocity, grounded, sprinting, crouch, deltaTime);
            }

            if (body != null)
            {
                body.Tick(localVelocity, grounded, crouch, lookPitch, motor.Settings.WalkSpeed, deltaTime);
            }

            if (footsteps != null)
            {
                footsteps.Tick(velocity, grounded, sprinting, crouch, deltaTime);
            }
        }

        public bool ThirdPerson => look.ThirdPersonDistance > 0f;

        /// <summary>Admin debug view to check the body animations from behind.</summary>
        public void SetThirdPerson(bool enabled)
        {
            look.ThirdPersonDistance = enabled ? 2.6f : 0f;
            SetBodyShadowsOnly(!enabled);
            if (viewmodel != null)
            {
                foreach (Renderer armsRenderer in viewmodel.GetComponentsInChildren<Renderer>(true))
                {
                    armsRenderer.enabled = !enabled;
                }
            }
        }

        private void SetBodyShadowsOnly(bool shadowsOnly)
        {
            if (bodyRoot == null)
            {
                return;
            }

            foreach (Renderer bodyRenderer in bodyRoot.GetComponentsInChildren<Renderer>(true))
            {
                bodyRenderer.shadowCastingMode = shadowsOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            }
        }

        private void OnJumped()
        {
            if (IsOwner && viewmodel != null)
            {
                viewmodel.OnJumped();
            }
        }

        private void OnLanded(float fallSpeed)
        {
            if (IsOwner)
            {
                look.AddLandingImpact(fallSpeed);
                if (viewmodel != null)
                {
                    viewmodel.OnLanded(fallSpeed);
                }
            }

            if (footsteps != null)
            {
                footsteps.PlayLanding(fallSpeed);
            }
        }
    }
}
