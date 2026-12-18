using UnityEngine;

namespace Sweep.Building
{
    /// <summary>A door leaf that swings around its hinge (or rolls up, for garage doors) when opened.</summary>
    public sealed class DoorLeaf : MonoBehaviour
    {
        public enum Motion
        {
            Swing = 0,
            Roll = 1   // garage door: rolls up into the top (pivot at the top edge)
        }

        public Motion Mode = Motion.Swing;
        public float OpenAngle = 95f;    // swing: degrees around local Y (sign picks the direction)
        public float RolledHeight = 0.06f; // roll: what is left of the leaf's height when open
        public float Speed = 3f;

        private bool open;
        private float t;
        private Quaternion closedRotation;
        private Vector3 closedScale;
        private bool initialised;

        private void Init()
        {
            if (initialised)
            {
                return;
            }

            initialised = true;
            closedRotation = transform.localRotation;
            closedScale = transform.localScale;
        }

        private void Awake()
        {
            Init();
        }

        public void SetOpen(bool value)
        {
            Init();
            open = value;
            enabled = true;
        }

        public bool IsOpen => open;

        private void Update()
        {
            float target = open ? 1f : 0f;
            t = Mathf.MoveTowards(t, target, Time.deltaTime * Speed);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            if (Mode == Motion.Swing)
            {
                transform.localRotation = closedRotation * Quaternion.Euler(0f, OpenAngle * eased, 0f);
            }
            else
            {
                transform.localScale = new Vector3(closedScale.x, closedScale.y * Mathf.Lerp(1f, RolledHeight, eased), closedScale.z);
            }

            if (Mathf.Approximately(t, target))
            {
                enabled = false;
            }
        }
    }
}
