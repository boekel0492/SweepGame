using UnityEngine;

namespace Sweep.Combat
{
    /// <summary>
    /// First-person armen uit het M4 FPS-pack (armen + animaties). De M4 zelf is verborgen; onze wapens hangen
    /// aan het wapen-bot (Main_j) en de magazijnen aan Mag1_j / Mag2_j, zodat de reload-animatie ze echt meeneemt.
    /// Het uiterlijk volgt de kleding van je karakter: blote armen, mouwen (bovenlijf) en handschoenen (handen).
    /// </summary>
    [DefaultExecutionOrder(110)]
    public sealed class FpsArms : MonoBehaviour
    {
        public const string Idle = "Idle";
        public const string Fire = "Fire";
        public const string Reload = "Reload";
        public const string ReloadEmpty = "ReloadEmpty";
        public const string Draw = "Draw";

        [SerializeField] private Animator animator;
        [SerializeField] private Transform weaponBone;
        [SerializeField] private Transform leftUpper;
        [SerializeField] private Transform leftLower;
        [SerializeField] private Transform leftHand;
        [SerializeField] private SkinnedMeshRenderer armsRenderer;

        [Header("Uitlijning (gezet door de builder, in Idle)")]
        [SerializeField] private Vector3 rootInCameraPosition;
        [SerializeField] private Quaternion rootInCameraRotation = Quaternion.identity;
        [Tooltip("Waar de linkerhand de M4-handguard vastheeft, in de ruimte van het wapen-bot.")]
        [SerializeField] private Vector3 leftGripInWeapon;

        [Header("Clip-lengtes (seconden)")]
        [SerializeField] private float reloadLength = 3.6f;
        [SerializeField] private float reloadEmptyLength = 3.8f;
        [SerializeField] private float drawLength = 1f;

        [Header("Kleding")]
        [SerializeField] private Material skinArm;
        [SerializeField] private Material sleeve;
        [SerializeField] private Material glove;
        [SerializeField] private Material bareHand;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private Transform leftTarget;
        private float leftWeight = 1f;
        private Material sleeveInstance;
        private bool hasTop;
        private Color topColor;
        private bool hasGloves;
        private bool clothingSet;
        private bool leftHidden;

        public Transform WeaponBone => weaponBone;
        public Vector3 RootInCameraPosition => rootInCameraPosition;
        public Quaternion RootInCameraRotation => rootInCameraRotation;
        public string State { get; private set; } = Idle;
        public float StateTime => animator != null ? animator.GetCurrentAnimatorStateInfo(0).normalizedTime : 0f;

        private void Awake()
        {
            if (animator != null)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
            }
        }

        private void OnEnable()
        {
            if (!clothingSet)
            {
                SetClothing(false, Color.gray, false);
            }
        }

        /// <summary>Linkerhand naar de handguard van óns wapen (de M4-animatie houdt de M4-handguard vast).</summary>
        public void SetLeftTarget(Transform target)
        {
            leftTarget = target;
        }

        /// <summary>Eenhandig (pistool zonder eigen animaties): de linkerarm klapt weg uit beeld.</summary>
        public void SetLeftHidden(bool hidden)
        {
            leftHidden = hidden;
            if (leftUpper != null)
            {
                leftUpper.localScale = hidden ? Vector3.one * 0.001f : Vector3.one;
            }
        }

        public void Play(string state, float duration = 0f)
        {
            if (animator == null || !animator.isActiveAndEnabled)
            {
                return;
            }

            float length = state == Reload ? reloadLength : state == ReloadEmpty ? reloadEmptyLength : state == Draw ? drawLength : 0f;
            animator.SetFloat(SpeedId, duration > 0.01f && length > 0f ? length / duration : 1f);
            animator.CrossFadeInFixedTime(state, state == Fire ? 0.02f : 0.12f, 0, 0f);
            State = state;
        }

        public void ToIdle()
        {
            if (animator != null && animator.isActiveAndEnabled)
            {
                animator.SetFloat(SpeedId, 1f);
                animator.CrossFadeInFixedTime(Idle, 0.15f);
            }

            State = Idle;
        }

        public void SetClothing(bool top, Color color, bool gloves)
        {
            if (clothingSet && top == hasTop && gloves == hasGloves && (!top || color == topColor))
            {
                return;
            }

            clothingSet = true;
            hasTop = top;
            topColor = color;
            hasGloves = gloves;
            if (armsRenderer == null)
            {
                return;
            }

            if (top && sleeve != null && sleeveInstance == null)
            {
                sleeveInstance = new Material(sleeve);
            }

            if (sleeveInstance != null)
            {
                sleeveInstance.SetColor("_BaseColor", color);
            }

            Material[] materials = armsRenderer.sharedMaterials;
            if (materials.Length >= 2)
            {
                materials[0] = top && sleeveInstance != null ? sleeveInstance : skinArm;
                materials[1] = gloves ? glove : bareHand;
                armsRenderer.sharedMaterials = materials;
            }
        }

        private void LateUpdate()
        {
            if (leftHidden || leftTarget == null || weaponBone == null || leftUpper == null || leftLower == null || leftHand == null)
            {
                return;
            }

            // Tijdens de reload stuurt de animatie de hand (naar het magazijn), anders corrigeren we naar onze handguard.
            bool free = State == Reload || State == ReloadEmpty || State == Draw;
            leftWeight = Mathf.MoveTowards(leftWeight, free ? 0f : 1f, Time.deltaTime * 6f);
            if (leftWeight <= 0.001f)
            {
                return;
            }

            Vector3 delta = leftTarget.position - weaponBone.TransformPoint(leftGripInWeapon);
            if (delta.sqrMagnitude < 0.0000001f)
            {
                return;
            }

            Quaternion handRotation = leftHand.rotation;
            Solve(leftHand.position + delta * leftWeight, leftLower.position - transform.up * 0.1f);
            leftHand.rotation = handRotation;
        }

        private void Solve(Vector3 goal, Vector3 hint)
        {
            Vector3 shoulder = leftUpper.position;
            float upperLength = Vector3.Distance(shoulder, leftLower.position);
            float lowerLength = Vector3.Distance(leftLower.position, leftHand.position);
            Vector3 toGoal = goal - shoulder;
            float distance = Mathf.Clamp(toGoal.magnitude, 0.01f, (upperLength + lowerLength) * 0.999f);
            Vector3 direction = toGoal.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(hint - shoulder, direction);
            if (bend.sqrMagnitude < 0.000001f)
            {
                bend = Vector3.ProjectOnPlane(leftLower.position - shoulder, direction);
            }

            bend.Normalize();
            float cos = Mathf.Clamp((upperLength * upperLength + distance * distance - lowerLength * lowerLength) / (2f * upperLength * distance), -1f, 1f);
            float sin = Mathf.Sqrt(1f - cos * cos);
            Vector3 elbow = shoulder + direction * (upperLength * cos) + bend * (upperLength * sin);
            leftUpper.rotation = Quaternion.FromToRotation(leftLower.position - shoulder, elbow - shoulder) * leftUpper.rotation;
            leftLower.rotation = Quaternion.FromToRotation(leftHand.position - leftLower.position, shoulder + direction * distance - leftLower.position) * leftLower.rotation;
        }
    }
}
