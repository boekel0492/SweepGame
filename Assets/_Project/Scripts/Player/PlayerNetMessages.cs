using Unity.Netcode;
using UnityEngine;

namespace Sweep.Player
{
    public struct PlayerInputMessage : INetworkSerializeByMemcpy
    {
        public const byte SprintBit = 1;
        public const byte CrouchBit = 2;
        public const byte JumpBit = 4;

        public uint Sequence;
        public float DeltaTime;
        public Vector2 Move;
        public float Yaw;
        public float Pitch;
        public byte Buttons;

        public PlayerInputState ToInputState()
        {
            return new PlayerInputState
            {
                Move = Move,
                Look = Vector2.zero,
                Sprint = (Buttons & SprintBit) != 0,
                CrouchPressed = (Buttons & CrouchBit) != 0,
                JumpPressed = (Buttons & JumpBit) != 0
            };
        }

        public static byte Pack(PlayerInputState state)
        {
            byte buttons = 0;
            if (state.Sprint)
            {
                buttons |= SprintBit;
            }

            if (state.CrouchPressed)
            {
                buttons |= CrouchBit;
            }

            if (state.JumpPressed)
            {
                buttons |= JumpBit;
            }

            return buttons;
        }
    }

    public struct PlayerNetState : INetworkSerializeByMemcpy
    {
        public Vector3 Position;
        public Vector3 HorizontalVelocity;
        public float VerticalVelocity;
        public float Yaw;
        public float Pitch;
        public float CrouchBlend;
        public bool Crouching;
        public bool Grounded;
        public bool Sprinting;
        public uint LastSequence;

        public MotorState ToMotorState()
        {
            return new MotorState
            {
                Position = Position,
                HorizontalVelocity = HorizontalVelocity,
                VerticalVelocity = VerticalVelocity,
                CrouchBlend = CrouchBlend,
                Crouching = Crouching,
                Grounded = Grounded,
                Sprinting = Sprinting
            };
        }
    }
}
