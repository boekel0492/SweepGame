using UnityEngine;

namespace Sweep.Player
{
    public struct PlayerInputState
    {
        public Vector2 Move;
        public Vector2 Look;
        public bool Sprint;
        public bool CrouchPressed;
        public bool JumpPressed;
    }
}
