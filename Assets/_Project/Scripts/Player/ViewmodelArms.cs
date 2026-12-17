using Sweep.Combat;
using UnityEngine;

namespace Sweep.Player
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Animator))]
    public sealed class ViewmodelArms : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform rightTarget;
        [SerializeField] private Transform leftTarget;
        [SerializeField] private Vector3 headOffset = new Vector3(0f, -0.1f, 0.06f);
        [SerializeField] private float maxShoulderForward = 0.15f;
        [SerializeField] private float maxShoulderHeight = -0.12f;

        private sealed class Arm
        {
            public Transform Upper;
            public Transform Lower;
            public Transform Hand;
            public Transform Middle;
            public Transform Index;
            public Transform Little;
            public Transform TwistA;
            public Transform TwistB;
            public Quaternion TwistARest;
            public Quaternion TwistBRest;
            public Quaternion HandRest;
            public Vector3 TwistAxis;
            public float Length;
            public bool Valid;
        }

        private Transform head;
        private Transform leftEye;
        private Transform rightEye;
        private Vector3 poseOffsetPosition;
        private Quaternion poseOffsetRotation = Quaternion.identity;
        private Quaternion weaponTwist = Quaternion.identity;
        private Arm right;
        private Arm left;
        private Quaternion baseRotation;
        private float yaw;
        private WeaponDefinition weapon;
        private string poseState = "Hold";
        private Vector3 leftReach;
        private float leftReachWeight;

        private void Awake()
        {
            if (animator == null)
            {
                animator = GetComponent<Animator>();
            }

            head = animator.GetBoneTransform(HumanBodyBones.Head);
            leftEye = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            rightEye = animator.GetBoneTransform(HumanBodyBones.RightEye);
            baseRotation = transform.localRotation;
            right = BuildArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal);
            left = BuildArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal);
        }

        public void SetTargets(Transform rightGrip, Transform leftGrip, WeaponDefinition definition)
        {
            rightTarget = rightGrip;
            leftTarget = leftGrip;
            weapon = definition;
            poseState = definition != null && definition.HoldPose != null ? definition.HoldPose.name : "Hold";
            PlayPose();
        }

        private void OnEnable()
        {
            PlayPose();
        }

        private void PlayPose()
        {
            if (animator != null && animator.isActiveAndEnabled && animator.HasState(0, Animator.StringToHash(poseState)))
            {
                animator.Play(poseState, 0, 0f);
            }
        }

        private Arm BuildArm(HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand, HumanBodyBones middle, HumanBodyBones index, HumanBodyBones little)
        {
            Arm arm = new Arm
            {
                Upper = animator.GetBoneTransform(upper),
                Lower = animator.GetBoneTransform(lower),
                Hand = animator.GetBoneTransform(hand),
                Middle = animator.GetBoneTransform(middle),
                Index = animator.GetBoneTransform(index),
                Little = animator.GetBoneTransform(little)
            };

            arm.Valid = arm.Upper != null && arm.Lower != null && arm.Hand != null && arm.Middle != null && arm.Index != null && arm.Little != null;
            if (!arm.Valid)
            {
                return arm;
            }

            arm.Length = Vector3.Distance(arm.Upper.position, arm.Lower.position) + Vector3.Distance(arm.Lower.position, arm.Hand.position);
            arm.HandRest = arm.Hand.localRotation;
            arm.TwistAxis = arm.Hand.localPosition.normalized;
            arm.TwistA = TwistChild(arm.Lower);
            arm.TwistB = arm.TwistA != null ? TwistChild(arm.TwistA) : null;
            if (arm.TwistA != null)
            {
                arm.TwistARest = arm.TwistA.localRotation;
            }

            if (arm.TwistB != null)
            {
                arm.TwistBRest = arm.TwistB.localRotation;
            }

            return arm;
        }

        private static Transform TwistChild(Transform parent)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name.Contains("Twist"))
                {
                    return child;
                }
            }

            return null;
        }

        private void LateUpdate()
        {
            Transform view = transform.parent;
            if (view == null || head == null || !right.Valid || !left.Valid)
            {
                return;
            }

            if (weapon != null && weapon.HoldPose != null && rightTarget != null && leftTarget != null)
            {
                Posed();
                return;
            }

            float wantedYaw = weapon != null ? weapon.BodyYaw : 0f;
            yaw = Mathf.MoveTowards(yaw, wantedYaw, 180f * Time.deltaTime);
            transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * baseRotation;

            if (rightTarget == null || leftTarget == null || weapon == null)
            {
                transform.position += view.TransformPoint(headOffset) - head.position;
                return;
            }

            Vector3 rightGoal = Goal(rightTarget, weapon.RightWristOffset);
            Vector3 leftGoal = Goal(leftTarget, weapon.LeftWristOffset);
            PlaceShoulders(view, rightGoal, leftGoal, weapon.ShoulderDrop, weapon.ArmReach);

            Transform space = rightTarget.parent != null ? rightTarget.parent : view;
            Vector3 down = -view.up;
            Vector3 side = view.right;
            Solve(right, rightGoal, (right.Upper.position + rightGoal) * 0.5f + down * 0.3f + side * 0.25f);
            Solve(left, leftGoal, (left.Upper.position + leftGoal) * 0.5f + down * 0.35f - side * 0.1f);
            Orient(right, space.TransformDirection(weapon.RightFingers), space.TransformDirection(weapon.RightThumbSide));
            Orient(left, space.TransformDirection(weapon.LeftFingers), space.TransformDirection(weapon.LeftThumbSide));
            Twist(right);
            Twist(left);
        }

        /// <summary>
        /// Laat de linkerhand (tijdelijk) naar een andere plek reiken, in de ruimte van het wapen
        /// (bijv. het magazijn of de grendel tijdens een reload). weight 0 = gewoon op de handguard.
        /// </summary>
        public void SetLeftReach(Vector3 weaponLocalPosition, float weight)
        {
            leftReach = weaponLocalPosition;
            leftReachWeight = Mathf.Clamp01(weight);
        }

        /// <summary>
        /// Extra draai van alleen het wapen (en de rechterhand) om de greep, in view-ruimte (pitch, yaw, roll).
        /// Voor de reload: het lichaam blijft staan, anders zwaait je schouder door beeld.
        /// </summary>
        public void SetWeaponTwist(Quaternion viewRotation)
        {
            weaponTwist = viewRotation;
        }

        public void SetPoseOffsets(Vector3 position, Quaternion rotation)
        {
            poseOffsetPosition = position;
            poseOffsetRotation = rotation;
        }

        private bool PoseFrame(out Quaternion frame)
        {
            Vector3 forward = weapon.PoseFromRightHand
                ? right.Hand.position - right.Lower.position
                : GripPoint(left, true) - GripPoint(right, false);
            Vector3 up = Vector3.ProjectOnPlane(transform.up, forward);
            if (forward.sqrMagnitude < 0.000001f || up.sqrMagnitude < 0.000001f)
            {
                frame = Quaternion.identity;
                return false;
            }

            frame = Quaternion.LookRotation(forward, up);
            return true;
        }

        private Quaternion WeaponLocalFrame()
        {
            Quaternion local = weapon.PoseFromRightHand
                ? Quaternion.identity
                : Quaternion.LookRotation(leftTarget.localPosition - rightTarget.localPosition, Vector3.up);
            return local * Quaternion.Euler(weapon.PoseRotationOffset);
        }

        private Vector3 Eye()
        {
            if (rightEye == null || leftEye == null)
            {
                return head.position + transform.up * 0.08f + transform.forward * 0.09f;
            }

            return weapon.PoseFromRightHand ? (rightEye.position + leftEye.position) * 0.5f : rightEye.position;
        }

        private void PlaceWeapon(Transform visual)
        {
            if (!PoseFrame(out Quaternion frame))
            {
                return;
            }

            visual.rotation = frame * Quaternion.Inverse(WeaponLocalFrame());
            visual.position += GripPoint(right, false) - visual.TransformPoint(rightTarget.localPosition + weapon.PoseGripOffset);
        }

        private void Posed()
        {
            Transform view = transform.parent;
            Transform visual = rightTarget.parent;
            if (visual == null || !PoseFrame(out Quaternion frame))
            {
                return;
            }

            transform.rotation = view.rotation * WeaponLocalFrame() * Quaternion.Inverse(frame) * transform.rotation;
            transform.position += view.position - Eye();

            if (visual.GetComponent<WeaponVisual>() is WeaponVisual weaponVisual && weaponVisual.Sight != null)
            {
                PlaceWeapon(visual);
                Vector3 toSight = weaponVisual.Sight.position - view.position;
                Vector3 wanted = view.forward * weapon.AimDistance;
                Vector3 correction = wanted - toSight;
                correction -= view.forward * Vector3.Dot(correction, view.forward) * 0.5f;
                transform.position += correction;
            }

            // Heup-houding en reload-kanteling draaien om de greep (rechterhand), niet om het oog:
            // anders zwaait het hele wapen door beeld (de sniper wees bij de reload naar de camera).
            PlaceWeapon(visual);
            Vector3 pivot = visual.TransformPoint(rightTarget.localPosition);
            Quaternion turn = view.rotation * poseOffsetRotation * Quaternion.Inverse(view.rotation);
            transform.SetPositionAndRotation(pivot + turn * (transform.position - pivot), turn * transform.rotation);
            transform.position += view.TransformVector(poseOffsetPosition);

            PlaceWeapon(visual);

            if (weaponTwist != Quaternion.identity)
            {
                Vector3 grip = visual.TransformPoint(rightTarget.localPosition);
                Quaternion twist = view.rotation * weaponTwist * Quaternion.Inverse(view.rotation);
                visual.SetPositionAndRotation(grip + twist * (visual.position - grip), twist * visual.rotation);
                right.Hand.rotation = twist * right.Hand.rotation;
            }

            Orient(left, visual.TransformDirection(weapon.LeftFingers), visual.TransformDirection(weapon.LeftThumbSide));
            Vector3 leftLocal = Vector3.Lerp(leftTarget.localPosition, leftReach, leftReachWeight);
            Vector3 error = visual.TransformPoint(leftLocal) - GripPoint(left, true);
            if (error.sqrMagnitude > 0.000001f)
            {
                Quaternion handRotation = left.Hand.rotation;
                // Tijdens een reload de elleboog omlaag houden, anders klapt de arm voor de camera.
                Vector3 hint = left.Lower.position - view.up * (0.35f * leftReachWeight);
                Solve(left, left.Hand.position + error, hint);
                left.Hand.rotation = handRotation;
            }

            Twist(left);
        }

        private static Vector3 GripPoint(Arm arm, bool isLeft)
        {
            Vector3 fingers = arm.Middle.position - arm.Hand.position;
            Vector3 palm = Vector3.Cross(fingers, arm.Index.position - arm.Little.position).normalized;
            if (isLeft)
            {
                palm = -palm;
            }

            return arm.Hand.position + fingers * 0.55f + palm * 0.035f;
        }

        private static Vector3 Goal(Transform target, Vector3 offset)
        {
            Transform space = target.parent;
            return space != null ? space.TransformPoint(target.localPosition + offset) : target.position;
        }

        private void PlaceShoulders(Transform view, Vector3 rightGoal, Vector3 leftGoal, float shoulderDrop, float reach)
        {
            Vector3 forward = view.forward;
            Vector3 middle = (right.Upper.position + left.Upper.position) * 0.5f;
            Vector3 anchor = (rightGoal + leftGoal) * 0.5f - view.up * shoulderDrop;
            float back = Mathf.Min(
                Back(rightGoal - anchor - (right.Upper.position - middle), forward, right.Length * reach),
                Back(leftGoal - anchor - (left.Upper.position - middle), forward, left.Length * reach));

            Vector3 local = view.InverseTransformPoint(anchor - forward * back);
            local.z = Mathf.Min(local.z, maxShoulderForward);
            local.y = Mathf.Min(local.y, maxShoulderHeight);
            transform.position += view.TransformPoint(local) - middle;
        }

        private static float Back(Vector3 toGoal, Vector3 forward, float length)
        {
            float along = Vector3.Dot(toGoal, forward);
            float disc = along * along - toGoal.sqrMagnitude + length * length;
            return disc > 0f ? -along + Mathf.Sqrt(disc) : -along;
        }

        private static void Solve(Arm arm, Vector3 goal, Vector3 hint)
        {
            Vector3 shoulder = arm.Upper.position;
            float upperLength = Vector3.Distance(shoulder, arm.Lower.position);
            float lowerLength = Vector3.Distance(arm.Lower.position, arm.Hand.position);
            Vector3 toGoal = goal - shoulder;
            float distance = Mathf.Clamp(toGoal.magnitude, 0.01f, (upperLength + lowerLength) * 0.999f);
            Vector3 direction = toGoal.normalized;

            Vector3 bend = Vector3.ProjectOnPlane(hint - shoulder, direction);
            if (bend.sqrMagnitude < 0.000001f)
            {
                bend = Vector3.ProjectOnPlane(arm.Lower.position - shoulder, direction);
            }

            bend.Normalize();
            float cos = Mathf.Clamp((upperLength * upperLength + distance * distance - lowerLength * lowerLength) / (2f * upperLength * distance), -1f, 1f);
            float sin = Mathf.Sqrt(1f - cos * cos);
            Vector3 elbow = shoulder + direction * (upperLength * cos) + bend * (upperLength * sin);

            arm.Upper.rotation = Quaternion.FromToRotation(arm.Lower.position - shoulder, elbow - shoulder) * arm.Upper.rotation;
            arm.Lower.rotation = Quaternion.FromToRotation(arm.Hand.position - arm.Lower.position, shoulder + direction * distance - arm.Lower.position) * arm.Lower.rotation;
        }

        private static void Orient(Arm arm, Vector3 fingers, Vector3 thumbSide)
        {
            Quaternion current = Quaternion.LookRotation(arm.Middle.position - arm.Hand.position, arm.Index.position - arm.Little.position);
            Quaternion wanted = Quaternion.LookRotation(fingers, thumbSide);
            arm.Hand.rotation = wanted * Quaternion.Inverse(current) * arm.Hand.rotation;
        }

        private static void Twist(Arm arm)
        {
            if (arm.TwistA == null)
            {
                return;
            }

            Quaternion handWorld = arm.Hand.rotation;
            Quaternion delta = arm.Hand.localRotation * Quaternion.Inverse(arm.HandRest);
            Vector3 axis = arm.TwistAxis;
            Vector3 projected = axis * Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), axis);
            Quaternion twist = new Quaternion(projected.x, projected.y, projected.z, delta.w);
            if (twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w < 0.000001f)
            {
                return;
            }

            twist = Normalize(twist);
            twist.ToAngleAxis(out float angle, out Vector3 twistAxis);
            if (angle > 180f)
            {
                angle -= 360f;
            }

            Vector3 axisA = Quaternion.Inverse(arm.TwistARest) * twistAxis;
            arm.TwistA.localRotation = arm.TwistARest * Quaternion.AngleAxis(angle * 0.25f, axisA);
            if (arm.TwistB != null)
            {
                Vector3 axisB = Quaternion.Inverse(arm.TwistBRest) * axisA;
                arm.TwistB.localRotation = arm.TwistBRest * Quaternion.AngleAxis(angle * 0.35f, axisB);
            }

            arm.Hand.rotation = handWorld;
        }

        private static Quaternion Normalize(Quaternion q)
        {
            float length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
        }
    }
}
