using UnityEngine;

namespace Sweep.Combat
{
    public static class Hitboxes
    {
        private const float StandingHeight = 1.8f;
        private const float CrouchHeight = 1.15f;

        public static bool Intersect(Vector3 start, Vector3 end, Vector3 feet, float crouch, out float fraction, out HitZone zone)
        {
            return Intersect(start, end, feet, crouch, 0f, out fraction, out zone);
        }

        /// <summary>
        /// Kogel (segment) tegen de hitboxen van een speler: hoofd, borst, buik, armen (links/rechts, volgen de kijkrichting) en benen.
        /// De dichtstbijzijnde treffer telt.
        /// </summary>
        public static bool Intersect(Vector3 start, Vector3 end, Vector3 feet, float crouch, float yaw, out float fraction, out HitZone zone)
        {
            fraction = float.MaxValue;
            zone = HitZone.Body;
            float scale = Mathf.Lerp(StandingHeight, CrouchHeight, crouch) / StandingHeight;
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            Vector3 right = facing * Vector3.right;
            Vector3 forward = facing * Vector3.forward;

            Test(SegmentSphere(start, end, feet + Vector3.up * (1.66f * scale), 0.13f, out float f), f, HitZone.Head, ref fraction, ref zone);
            Test(SegmentCapsule(start, end, feet + Vector3.up * (1.22f * scale), feet + Vector3.up * (1.48f * scale), 0.22f, out f), f, HitZone.Body, ref fraction, ref zone);
            Test(SegmentCapsule(start, end, feet + Vector3.up * (0.96f * scale), feet + Vector3.up * (1.2f * scale), 0.2f, out f), f, HitZone.Stomach, ref fraction, ref zone);
            Test(SegmentCapsule(start, end, feet + Vector3.up * 0.12f, feet + Vector3.up * (0.92f * scale), 0.17f, out f), f, HitZone.Limb, ref fraction, ref zone);

            // Armen: van de schouder naar voren-omlaag (je houdt een wapen vast).
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 shoulder = feet + Vector3.up * (1.44f * scale) + right * (0.25f * side);
                Vector3 hand = feet + Vector3.up * (1.16f * scale) + right * (0.16f * side) + forward * 0.32f;
                Test(SegmentCapsule(start, end, hand, shoulder, 0.07f, out f), f, HitZone.Arm, ref fraction, ref zone);
            }

            return fraction <= 1f;
        }

        private static void Test(bool hit, float candidate, HitZone candidateZone, ref float fraction, ref HitZone zone)
        {
            if (hit && candidate < fraction)
            {
                fraction = candidate;
                zone = candidateZone;
            }
        }

        private static bool SegmentSphere(Vector3 start, Vector3 end, Vector3 center, float radius, out float fraction)
        {
            fraction = float.MaxValue;
            Vector3 direction = end - start;
            float a = Vector3.Dot(direction, direction);
            if (a < 0.000001f)
            {
                return false;
            }

            Vector3 offset = start - center;
            float b = 2f * Vector3.Dot(offset, direction);
            float c = Vector3.Dot(offset, offset) - radius * radius;
            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f)
            {
                return false;
            }

            float root = Mathf.Sqrt(discriminant);
            float t = (-b - root) / (2f * a);
            if (t < 0f)
            {
                t = (-b + root) / (2f * a);
                if (t < 0f)
                {
                    return false;
                }

                t = 0f;
            }

            if (t > 1f)
            {
                return false;
            }

            fraction = t;
            return true;
        }

        private static bool SegmentCapsule(Vector3 start, Vector3 end, Vector3 bottom, Vector3 top, float radius, out float fraction)
        {
            fraction = float.MaxValue;
            ClosestPoints(start, end, bottom, top, out float s, out Vector3 onSegment, out Vector3 onAxis);
            float distance = Vector3.Distance(onSegment, onAxis);
            if (distance > radius)
            {
                return false;
            }

            float length = Vector3.Distance(start, end);
            if (length < 0.0001f)
            {
                return false;
            }

            float back = Mathf.Sqrt(Mathf.Max(0f, radius * radius - distance * distance)) / length;
            fraction = Mathf.Clamp01(s - back);
            return true;
        }

        private static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out Vector3 c1, out Vector3 c2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);
            float t;

            if (a <= 0.000001f && e <= 0.000001f)
            {
                s = 0f;
                c1 = p1;
                c2 = p2;
                return;
            }

            if (a <= 0.000001f)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 0.000001f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denominator = a * e - b * b;
                    s = denominator != 0f ? Mathf.Clamp01((b * f - c * e) / denominator) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }

            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }
    }
}
