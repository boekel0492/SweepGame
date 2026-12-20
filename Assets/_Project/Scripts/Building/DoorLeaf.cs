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

        /// <summary>0 = dicht, 1 = helemaal open.</summary>
        public float Progress => t;

        /// <summary>True while a player is in the way: the leaf waits instead of shoving them.</summary>
        public bool IsBlocked { get; private set; }

        private BoxCollider box;

        private void Update()
        {
            float target = open ? 1f : 0f;
            float previous = t;
            float step = Time.deltaTime * Speed;
            t = Mathf.MoveTowards(t, target, step);

            // Een deur duwt nooit een speler weg: zou het blad in zijn volgende standen (met een stap
            // vooruitkijken) een speler raken, dan blijft het staan en gaat verder zodra de weg vrij is.
            // (Een CharacterController waar een bewegend blad in schuift wordt anders met tientallen m/s
            // naar buiten gedrukt.)
            float ahead = Mathf.MoveTowards(t, target, step * 3f);
            IsBlocked = !Mathf.Approximately(previous, t) && (TouchesPlayer(t) || TouchesPlayer(ahead));
            if (IsBlocked)
            {
                t = previous;
                ApplyPose(t);
                return;
            }

            ApplyPose(t);

            if (Mathf.Approximately(t, target))
            {
                enabled = false;
            }
        }

        private void ApplyPose(float progress)
        {
            float eased = Mathf.SmoothStep(0f, 1f, progress);
            if (Mode == Motion.Swing)
            {
                transform.localRotation = closedRotation * Quaternion.Euler(0f, OpenAngle * eased, 0f);
            }
            else
            {
                transform.localScale = new Vector3(closedScale.x, closedScale.y * Mathf.Lerp(1f, RolledHeight, eased), closedScale.z);
            }
        }

        private static CharacterController[] players = new CharacterController[0];
        private static float playersRefreshedAt = -1f;

        /// <summary>Raakt het blad in stand <paramref name="progress"/> een speler? Getest tegen elke
        /// CharacterController zelf (geen algemene overlap-query die bij veel colliders spelers kan missen).</summary>
        private bool TouchesPlayer(float progress)
        {
            if (box == null)
            {
                box = GetComponentInChildren<BoxCollider>();
                if (box == null)
                {
                    return false;
                }
            }

            if (Time.time - playersRefreshedAt > 1f || playersRefreshedAt < 0f)
            {
                players = FindObjectsByType<CharacterController>(FindObjectsInactive.Exclude);
                playersRefreshedAt = Time.time;
            }

            Quaternion keepRotation = transform.localRotation;
            Vector3 keepScale = transform.localScale;
            ApplyPose(progress);
            Vector3 boxPosition = box.transform.position;
            Quaternion boxRotation = box.transform.rotation;
            Vector3 centre = box.transform.TransformPoint(box.center);
            transform.localRotation = keepRotation;
            transform.localScale = keepScale;

            float reach = Mathf.Max(box.size.x, Mathf.Max(box.size.y, box.size.z)) + 1f;
            foreach (CharacterController player in players)
            {
                if (player == null || !player.enabled || (player.transform.position - centre).sqrMagnitude > reach * reach)
                {
                    continue;
                }

                // Marge: de speler dikker maken met zijn skin width (daarbinnen duwt de controller zich al weg)
                // plus een paar centimeter, zodat het blad vóór elk contact stopt.
                float radius = player.radius;
                player.radius = radius + player.skinWidth + 0.04f;
                bool hit = Physics.ComputePenetration(box, boxPosition, boxRotation, player, player.transform.position, player.transform.rotation, out _, out _);
                player.radius = radius;
                if (hit)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
