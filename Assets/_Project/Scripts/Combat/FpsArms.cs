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
        [SerializeField] private Transform rightUpper;
        [SerializeField] private Transform rightLower;
        [SerializeField] private Transform rightHand;
        [SerializeField] private SkinnedMeshRenderer armsRenderer;
        [Tooltip("Kopieën van onze magazijnen aan Mag2_j (het nieuwe magazijn in de reload). Alleen zichtbaar tijdens de reload.")]
        [SerializeField] private GameObject[] spareMagazines = new GameObject[0];
        [Tooltip("Onze magazijnen aan Mag1_j (geweren). Index gelijk aan magazineOwners.")]
        [SerializeField] private GameObject[] weaponMagazines = new GameObject[0];
        [Tooltip("Het wapen (visual) waar elk magazijn bij hoort; ook voor spareMagazines.")]
        [SerializeField] private GameObject[] magazineOwners = new GameObject[0];
        [Tooltip("Onderdelen van de M4 zelf die nooit zichtbaar mogen zijn.")]
        [SerializeField] private Renderer[] hiddenParts = new Renderer[0];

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

        // Pistool: eigen houding op dezelfde armen (de M4-animatie is voor een geweer).
        private WeaponVisual pistolVisual;
        private WeaponDefinition pistolDef;
        private float pistolAim;
        private float pistolSupport;
        private float stateStart;
        private float stateDuration;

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

        /// <summary>
        /// Pistool-houding aan (visual + definitie) of uit (null). De armen blijven in Idle (ademhaling, vingers);
        /// het pistool staat vast in beeld, beide handen eromheen, en draw/reload/terugslag doen we zelf.
        /// </summary>
        public void SetPistol(WeaponVisual visual, WeaponDefinition definition)
        {
            pistolVisual = visual;
            pistolDef = visual != null ? definition : null;
            pistolAim = 0f;
            pistolSupport = 0f;
            if (visual == null && leftUpper != null && !leftHidden)
            {
                leftUpper.localScale = Vector3.one;
            }
            if (visual != null)
            {
                visual.ResetMovingParts();
            }
        }

        public bool PistolMode => pistolVisual != null && pistolDef != null;

        /// <summary>Voor 'vm dump': welke onderdelen er zijn.</summary>
        public string Diagnose()
        {
            return "bone=" + (weaponBone != null) + " rU=" + (rightUpper != null) + " rL=" + (rightLower != null) + " rH=" + (rightHand != null)
                + " lU=" + (leftUpper != null) + " lL=" + (leftLower != null) + " lH=" + (leftHand != null)
                + " grip=" + (pistolVisual != null && pistolVisual.GripRight != null) + " hidden=" + hiddenParts.Length + " mags=" + weaponMagazines.Length
                + " lastPistolFrame=" + lastPistolFrame + " frame=" + Time.frameCount
                + " gripAfterPlace=" + debugGrip.ToString("F3") + " target=" + debugTarget.ToString("F3") + " animMode=" + (animator != null ? animator.updateMode.ToString() : "-");
        }

        private int lastPistolFrame = -1;
        private Vector3 debugGrip;
        private Vector3 debugTarget;

        /// <summary>0 = heup, 1 = richten (vizier op het midden).</summary>
        public void SetPistolAim(float aim)
        {
            pistolAim = Mathf.Clamp01(aim);
        }

        public void Play(string state, float duration = 0f)
        {
            if (animator == null || !animator.isActiveAndEnabled)
            {
                return;
            }

            if (PistolMode)
            {
                // Geen geweer-clips: de pistool-animatie doen we zelf in LateUpdate.
                State = state == Fire ? Idle : state;
                stateStart = Time.time;
                stateDuration = duration > 0.01f ? duration : state == Draw ? 0.45f : 0f;
                return;
            }

            int hash = Animator.StringToHash(state);
            if (state == ReloadEmpty && !animator.HasState(0, hash))
            {
                // Geen lege-reload-clip in de controller: gewone reload.
                state = Reload;
                hash = Animator.StringToHash(state);
            }

            if (!animator.HasState(0, hash))
            {
                Debug.LogWarning("[Sweep] FPS-armen: animatie-state '" + state + "' bestaat niet in de controller.");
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
            // De M4 zelf blijft altijd verborgen (iets anders kan renderers weer aanzetten).
            for (int i = 0; i < hiddenParts.Length; i++)
            {
                if (hiddenParts[i] != null && hiddenParts[i].enabled)
                {
                    hiddenParts[i].enabled = false;
                }
            }

            // Magazijnen hangen aan de M4-botten, niet onder hun wapen: alleen die van het wapen in je hand tonen,
            // en het reservemagazijn (Mag2_j) alleen tijdens de reload.
            bool reloading = State == Reload || State == ReloadEmpty;
            for (int i = 0; i < weaponMagazines.Length; i++)
            {
                bool owned = i < magazineOwners.Length && magazineOwners[i] != null && magazineOwners[i].activeSelf;
                SetActive(weaponMagazines[i], owned);
                SetActive(i < spareMagazines.Length ? spareMagazines[i] : null, owned && reloading && !PistolMode);
            }

            // De animatie zet elk frame de schaal van de botten terug: verberg de linkerarm (eenhandig) daarom hier opnieuw.
            if (leftHidden && leftUpper != null)
            {
                leftUpper.localScale = Vector3.one * 0.001f;
            }

            if (PistolMode && weaponBone != null && rightUpper != null && rightLower != null && rightHand != null
                && leftUpper != null && leftLower != null && leftHand != null && pistolVisual.GripRight != null)
            {
                UpdatePistol();
                return;
            }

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
            Solve(leftUpper, leftLower, leftHand, leftHand.position + delta * leftWeight, leftLower.position - transform.up * 0.1f);
            leftHand.rotation = handRotation;
        }

        private void UpdatePistol()
        {
            lastPistolFrame = Time.frameCount;
            Transform view = transform.parent;
            if (view == null)
            {
                return;
            }

            // 1. Hoe de handen het wapen-bot vasthouden in dit frame van de Idle-animatie.
            Vector3 rightInWeapon = weaponBone.InverseTransformPoint(rightHand.position);
            Quaternion rightRotInWeapon = Quaternion.Inverse(weaponBone.rotation) * rightHand.rotation;
            Quaternion leftRotInWeapon = Quaternion.Inverse(weaponBone.rotation) * leftHand.rotation;
            Vector3 rightElbow = rightLower.position;
            Vector3 leftElbow = leftLower.position;

            // 2. Wat ViewmodelWeapon met de armen deed t.o.v. de rust (terugslag, reload-lift): dat krijgt het pistool ook.
            Matrix4x4 rest = Matrix4x4.TRS(rootInCameraPosition + pistolDef.PistolArmsOffset + pistolDef.PistolAimArmsShift * pistolAim, rootInCameraRotation, transform.localScale);
            Matrix4x4 now = Matrix4x4.TRS(transform.localPosition, transform.localRotation, transform.localScale);
            Matrix4x4 delta = now * rest.inverse;
            Quaternion deltaRotation = delta.rotation;

            float t = stateDuration > 0f ? Mathf.Clamp01((Time.time - stateStart) / stateDuration) : 1f;
            bool reloading = State == Reload || State == ReloadEmpty;
            bool drawing = State == Draw && t < 1f;

            // 3. Houding van de greep in camera-ruimte: heup (PoseHipOffset/Rotation) of richten (vizier op het midden).
            Quaternion visualRotation = pistolVisual.transform.rotation;
            Vector3 sightFromGrip = pistolVisual.Sight != null
                ? Quaternion.Inverse(visualRotation) * (pistolVisual.Sight.position - pistolVisual.GripRight.position)
                : new Vector3(0f, 0.1f, 0.05f);
            Vector3 hipGrip = pistolDef.PoseHipOffset;
            Quaternion hipRotation = Quaternion.Euler(pistolDef.PoseHipRotation);
            Vector3 aimGrip = new Vector3(0f, 0f, pistolDef.AimDistance) + pistolDef.AimOffset - sightFromGrip;
            float aim = reloading || drawing ? 0f : pistolAim;
            Vector3 grip = Vector3.Lerp(hipGrip, aimGrip, aim);
            Quaternion rotation = Quaternion.Slerp(hipRotation, Quaternion.identity, aim);

            if (drawing)
            {
                // Draw: van onder uit beeld omhoog, loop eerst naar beneden.
                float down = 1f - Mathf.SmoothStep(0f, 1f, t);
                grip += new Vector3(0.02f, -0.16f, -0.06f) * down;
                rotation = rotation * Quaternion.Euler(45f * down, 0f, -15f * down);
            }

            if (reloading)
            {
                // Reload: pistool kantelt met de magazijnkant naar je toe en iets omhoog.
                float tilt = Seg(t, 0f, 0.14f) * (1f - Seg(t, 0.84f, 1f));
                grip += new Vector3(-0.03f, 0.03f, -0.02f) * tilt;
                rotation = rotation * Quaternion.Euler(-12f * tilt, 18f * tilt, 28f * tilt);
            }

            Quaternion worldRotation = view.rotation * deltaRotation * rotation;
            Vector3 worldGrip = view.TransformPoint(delta.MultiplyPoint3x4(grip));

            // 4. Wapen-bot zo zetten dat onze greep daar staat (het pistool hangt aan dat bot).
            weaponBone.rotation = worldRotation * Quaternion.Inverse(pistolVisual.transform.localRotation);
            weaponBone.position += worldGrip - pistolVisual.GripRight.position;
            debugGrip = view.InverseTransformPoint(pistolVisual.GripRight.position);
            debugTarget = grip;

            // 5. Magazijn: eruit, uit beeld, nieuw magazijn erin.
            if (reloading)
            {
                float outAmount = Seg(t, 0.16f, 0.36f);
                float inAmount = Seg(t, 0.5f, 0.72f);
                float depth = outAmount * (1f - inAmount) * 0.35f;
                pistolVisual.PoseMagazine(new Vector3(0f, -depth, -depth * 0.2f), Quaternion.Euler(-20f * depth, 0f, 0f));
            }
            else
            {
                pistolVisual.PoseMagazine(Vector3.zero, Quaternion.identity);
            }

            // 6. Rechterhand: dezelfde greep als in de animatie, nu om het pistool.
            Vector3 rightGoal = weaponBone.TransformPoint(rightInWeapon);
            Quaternion rightRotation = weaponBone.rotation * rightRotInWeapon;
            Solve(rightUpper, rightLower, rightHand, rightGoal, rightElbow - view.up * 0.08f);
            rightHand.rotation = rightRotation;

            // Het pistool zit VAST in de hand: kan de arm het doel niet halen, dan gaat het pistool mee met de hand
            // in plaats van los in de lucht te blijven hangen.
            weaponBone.rotation = rightHand.rotation * Quaternion.Inverse(rightRotInWeapon);
            weaponBone.position += rightHand.position - weaponBone.TransformPoint(rightInWeapon);
            rightGoal = rightHand.position;
            worldRotation = pistolVisual.transform.rotation;

            // 7. Linkerhand: om de rechterhand heen (PistolLeftOffset/Rotation, wapen-ruimte); bij de reload naar het magazijn.
            Quaternion leftTurn = worldRotation * Quaternion.Euler(pistolDef.PistolLeftRotation) * Quaternion.Inverse(worldRotation);
            Quaternion leftRotation = leftTurn * weaponBone.rotation * leftRotInWeapon;
            // Heup: alleen de rechterhand; bij richten komt de linkerhand erbij (support-greep).
            pistolSupport = Mathf.MoveTowards(pistolSupport, aim > 0.25f ? 1f : 0f, Time.deltaTime * 5f);
            Vector3 support = rightGoal + worldRotation * pistolDef.PistolLeftOffset;
            Vector3 away = rightGoal + view.rotation * new Vector3(-0.12f, -0.35f, -0.12f);
            Vector3 leftGoal = Vector3.Lerp(away, support, Mathf.SmoothStep(0f, 1f, pistolSupport));
            bool leftVisible = pistolSupport > 0.01f;
            if (reloading)
            {
                // Linkerhand komt van onder uit beeld met het nieuwe magazijn en gaat daarna weer weg.
                Vector3 magazine = pistolVisual.Magazine != null ? pistolVisual.Magazine.position : rightGoal;
                Vector3 atMagazine = magazine + worldRotation * new Vector3(-0.03f, -0.07f, 0f);
                leftGoal = Vector3.Lerp(away, atMagazine, Seg(t, 0.4f, 0.54f));
                leftGoal = Vector3.Lerp(leftGoal, away, Seg(t, 0.74f, 0.92f));
                leftVisible = t > 0.3f && t < 0.95f;
            }

            leftUpper.localScale = leftVisible ? Vector3.one : Vector3.one * 0.001f;
            Solve(leftUpper, leftLower, leftHand, leftGoal, leftElbow - view.up * 0.08f);
            leftHand.rotation = leftRotation;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
            {
                target.SetActive(active);
            }
        }

        private static float Seg(float t, float a, float b)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
        }

        private static void Solve(Transform upper, Transform lower, Transform hand, Vector3 goal, Vector3 hint)
        {
            Vector3 shoulder = upper.position;
            float upperLength = Vector3.Distance(shoulder, lower.position);
            float lowerLength = Vector3.Distance(lower.position, hand.position);
            Vector3 toGoal = goal - shoulder;
            float distance = Mathf.Clamp(toGoal.magnitude, 0.01f, (upperLength + lowerLength) * 0.999f);
            Vector3 direction = toGoal.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(hint - shoulder, direction);
            if (bend.sqrMagnitude < 0.000001f)
            {
                bend = Vector3.ProjectOnPlane(lower.position - shoulder, direction);
            }

            bend.Normalize();
            float cos = Mathf.Clamp((upperLength * upperLength + distance * distance - lowerLength * lowerLength) / (2f * upperLength * distance), -1f, 1f);
            float sin = Mathf.Sqrt(1f - cos * cos);
            Vector3 elbow = shoulder + direction * (upperLength * cos) + bend * (upperLength * sin);
            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, shoulder + direction * distance - lower.position) * lower.rotation;
        }
    }
}
