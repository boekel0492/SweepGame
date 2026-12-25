using System;
using UnityEngine;

namespace Sweep.Player
{
    public enum Stance
    {
        Standing,
        Crouching
    }

    public struct MotorState
    {
        public Vector3 Position;
        public Vector3 HorizontalVelocity;
        public float VerticalVelocity;
        public float CrouchBlend;
        public bool Crouching;
        public bool Grounded;
        public bool Sprinting;
    }

    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] private PlayerMovementSettings settings;
        [SerializeField] private LayerMask obstacleMask = ~0;

        private CharacterController controller;
        private Vector3 horizontalVelocity;
        private float verticalVelocity;
        private bool grounded;

        public event Action Jumped;
        public event Action<float> Landed;

        public PlayerMovementSettings Settings => settings;
        public bool EventsEnabled { get; set; } = true;
        public Stance Stance { get; private set; }
        public float CrouchBlend { get; private set; }
        public bool IsGrounded => grounded;
        public bool IsSprinting { get; private set; }
        public float SpeedScale { get; set; } = 1f;
        public Vector3 HorizontalVelocity => horizontalVelocity;
        public float VerticalVelocity => verticalVelocity;
        public float EyeHeight => Mathf.Lerp(settings.StandingEyeHeight, settings.CrouchEyeHeight, CrouchBlend);

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            controller.radius = settings.Radius;
            ApplyHeight(settings.StandingHeight);
        }

        public MotorState GetState()
        {
            return new MotorState
            {
                Position = transform.position,
                HorizontalVelocity = horizontalVelocity,
                VerticalVelocity = verticalVelocity,
                CrouchBlend = CrouchBlend,
                Crouching = Stance == Stance.Crouching,
                Grounded = grounded,
                Sprinting = IsSprinting
            };
        }

        public void SetState(MotorState state)
        {
            controller.enabled = false;
            transform.position = state.Position;
            controller.enabled = true;
            horizontalVelocity = state.HorizontalVelocity;
            verticalVelocity = state.VerticalVelocity;
            CrouchBlend = state.CrouchBlend;
            Stance = state.Crouching ? Stance.Crouching : Stance.Standing;
            grounded = state.Grounded;
            IsSprinting = state.Sprinting;
            ApplyHeight(Mathf.Lerp(settings.StandingHeight, settings.CrouchHeight, CrouchBlend));
        }

        public void Fly(Vector3 direction, bool fast, float deltaTime)
        {
            controller.enabled = false;
            transform.position += Vector3.ClampMagnitude(direction, 1f) * (fast ? 25f : 8f) * deltaTime;
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            grounded = false;
            IsSprinting = false;
        }

        public void Tick(PlayerInputState input, float deltaTime)
        {
            if (!controller.enabled)
            {
                controller.enabled = true;
            }

            UpdateStance(input, deltaTime);
            if (TickLadder(input, deltaTime))
            {
                return;
            }

            UpdateHorizontal(input, deltaTime);
            UpdateVertical(input, deltaTime);

            float fallSpeed = -verticalVelocity;
            Vector3 motion = (horizontalVelocity + Vector3.up * verticalVelocity) * deltaTime;
            CollisionFlags flags = controller.Move(motion);

            if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            {
                verticalVelocity = 0f;
            }

            // Neem de werkelijke snelheid over (muren remmen af), maar nooit sneller dan wat de speler
            // zelf wilde: als de controller uit een overlap wordt gedrukt (bewegend object, deur)
            // telt die sprong anders als tientallen m/s en wordt de speler weggeschoten.
            Vector3 actual = controller.velocity;
            Vector3 actualHorizontal = new Vector3(actual.x, 0f, actual.z);
            horizontalVelocity = Vector3.ClampMagnitude(actualHorizontal, horizontalVelocity.magnitude);

            bool nowGrounded = controller.isGrounded;
            if (EventsEnabled && nowGrounded && !grounded && fallSpeed > settings.SoftLandingSpeed)
            {
                Landed?.Invoke(fallSpeed);
            }

            grounded = nowGrounded;
        }

        private const float LadderSpeed = 2.4f;

        /// <summary>
        /// Ladders: naar de sporten kijken en vooruit = omhoog, achteruit = omlaag, niets = blijven hangen. Wie in het
        /// klimgat stapt pakt de ladder vanzelf vast. Onderaan loop je er gewoon vanaf.
        /// </summary>
        private bool TickLadder(PlayerInputState input, float deltaTime)
        {
            Ladder ladder = Ladder.Find(transform.position, out Vector3 local);
            if (ladder == null)
            {
                return false;
            }

            float facing = Vector3.Dot(transform.forward, ladder.transform.forward);
            float climb = Mathf.Abs(facing) > 0.35f ? Mathf.Clamp(input.Move.y, -1f, 1f) * Mathf.Sign(facing) : 0f;
            bool atBottom = local.y < 0.15f;
            bool atTop = local.y > ladder.Height + 0.05f;
            if (atTop && !grounded && climb > 0.1f)
            {
                // Bovenaan: over de rand stappen tot er weer vloer onder de voeten is (bij de kade zit daar een halve meter tussen).
                horizontalVelocity = Vector3.zero;
                verticalVelocity = 0f;
                controller.Move(ladder.transform.forward * (LadderSpeed * deltaTime));
                grounded = controller.isGrounded;
                return true;
            }

            if ((atBottom && climb < 0.1f) || (atTop && climb > -0.1f) || (atTop && grounded))
            {
                return false;
            }

            // Naar het midden van de ladder trekken, zodat je niet aan de rand van het gat blijft haken.
            Vector3 pull = ladder.transform.rotation * new Vector3(Mathf.Clamp(-local.x * 4f, -1.2f, 1.2f), 0f, Mathf.Clamp((0.08f - local.z) * 4f, -1.2f, 1.2f));
            horizontalVelocity = Vector3.zero;
            verticalVelocity = 0f;
            IsSprinting = false;
            controller.Move((pull + Vector3.up * (climb * LadderSpeed)) * deltaTime);
            grounded = controller.isGrounded;
            return true;
        }

        private void UpdateStance(PlayerInputState input, float deltaTime)
        {
            if (input.CrouchPressed)
            {
                if (Stance == Stance.Standing)
                {
                    Stance = Stance.Crouching;
                }
                else if (CanStandUp())
                {
                    Stance = Stance.Standing;
                }
            }

            if (input.JumpPressed && Stance == Stance.Crouching && CanStandUp())
            {
                Stance = Stance.Standing;
            }

            float target = Stance == Stance.Crouching ? 1f : 0f;
            float previous = CrouchBlend;
            CrouchBlend = Mathf.MoveTowards(CrouchBlend, target, settings.CrouchTransitionSpeed * deltaTime);

            if (!Mathf.Approximately(previous, CrouchBlend))
            {
                ApplyHeight(Mathf.Lerp(settings.StandingHeight, settings.CrouchHeight, CrouchBlend));
            }
        }

        private void UpdateHorizontal(PlayerInputState input, float deltaTime)
        {
            Vector2 move = Vector2.ClampMagnitude(input.Move, 1f);
            IsSprinting = input.Sprint && Stance == Stance.Standing && move.y > 0.5f && (grounded || IsSprinting);

            float speed = settings.WalkSpeed;
            if (Stance == Stance.Crouching)
            {
                speed = settings.CrouchSpeed;
            }
            else if (IsSprinting)
            {
                speed = settings.SprintSpeed;
            }

            speed *= SpeedScale;
            float forward = move.y < 0f ? move.y * settings.BackwardMultiplier : move.y;
            Vector3 local = new Vector3(move.x * settings.StrafeMultiplier, 0f, forward);
            Vector3 target = transform.TransformDirection(local) * speed;

            float rate = target.sqrMagnitude >= horizontalVelocity.sqrMagnitude ? settings.Acceleration : settings.Deceleration;
            if (!grounded)
            {
                rate *= settings.AirControl;
            }

            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, target, rate * deltaTime);
        }

        private void UpdateVertical(PlayerInputState input, float deltaTime)
        {
            if (grounded)
            {
                if (input.JumpPressed && Stance == Stance.Standing && CrouchBlend < 0.1f)
                {
                    verticalVelocity = Mathf.Sqrt(2f * settings.Gravity * settings.JumpHeight);
                    grounded = false;
                    if (EventsEnabled)
                    {
                        Jumped?.Invoke();
                    }
                    return;
                }

                if (verticalVelocity < 0f)
                {
                    verticalVelocity = -settings.GroundStickForce;
                    return;
                }
            }

            verticalVelocity = Mathf.Max(verticalVelocity - settings.Gravity * deltaTime, -settings.MaxFallSpeed);
        }

        private bool CanStandUp()
        {
            float radius = controller.radius * 0.95f;
            Vector3 start = transform.position + Vector3.up * (controller.height - radius);
            float distance = settings.StandingHeight - controller.height + 0.05f;
            if (distance <= 0f)
            {
                return true;
            }

            return !Physics.SphereCast(start, radius, Vector3.up, out _, distance, obstacleMask, QueryTriggerInteraction.Ignore);
        }

        private void ApplyHeight(float height)
        {
            controller.height = height;
            controller.center = new Vector3(0f, height * 0.5f, 0f);
        }
    }
}
