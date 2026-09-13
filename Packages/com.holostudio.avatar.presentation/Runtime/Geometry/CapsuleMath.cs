using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>A body capsule resolved to world space for the current frame.</summary>
    public readonly struct WorldCapsule
    {
        public WorldCapsule(int index, BodyRegion region, Vector3 start, Vector3 end, float radius)
        {
            Index = index;
            Region = region;
            Start = start;
            End = end;
            Radius = radius;
        }

        public int Index { get; }
        public BodyRegion Region { get; }
        public Vector3 Start { get; }
        public Vector3 End { get; }
        public float Radius { get; }
    }

    /// <summary>Capsule geometry for intersection and touch tests. No per-vertex work (04 §4.6).</summary>
    public static class CapsuleMath
    {
        /// <summary>Resolves bone-local capsules to world space, scaling radii by the bone's largest scale axis.</summary>
        public static void ToWorld(IReadOnlyList<BodyCapsule> capsules, List<WorldCapsule> result)
        {
            result.Clear();
            for (var i = 0; i < capsules.Count; i++)
            {
                var capsule = capsules[i];
                if (capsule.Bone == null) continue;
                var scale = capsule.Bone.lossyScale;
                var radius = capsule.RadiusM * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                result.Add(new WorldCapsule(i, capsule.Region, capsule.Bone.TransformPoint(capsule.LocalStart),
                    capsule.Bone.TransformPoint(capsule.LocalEnd), radius));
            }
        }

        public static Vector3 ClosestPointOnSegment(Vector3 point, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            var lengthSquared = ab.sqrMagnitude;
            if (lengthSquared < 1e-12f) return a;
            var t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / lengthSquared);
            return a + ab * t;
        }

        /// <summary>
        /// Index into <paramref name="capsules"/> of the capsule containing <paramref name="point"/>, choosing the one whose
        /// axis is nearest when capsules overlap; -1 if none contains it.
        /// </summary>
        public static int FindContaining(Vector3 point, List<WorldCapsule> capsules)
        {
            var best = -1;
            var bestDistance = float.PositiveInfinity;
            for (var i = 0; i < capsules.Count; i++)
            {
                var capsule = capsules[i];
                var distance = (point - ClosestPointOnSegment(point, capsule.Start, capsule.End)).sqrMagnitude;
                if (distance <= capsule.Radius * capsule.Radius && distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>
        /// Closest approach between a ray and a capsule axis. Returns the distance from the axis and the point on the ray
        /// at closest approach.
        /// </summary>
        public static float RayToSegment(Ray ray, Vector3 a, Vector3 b, out Vector3 pointOnRay, out Vector3 pointOnSegment)
        {
            var d1 = ray.direction;
            var d2 = b - a;
            var r = ray.origin - a;
            var e = Vector3.Dot(d2, d2);
            var f = Vector3.Dot(d2, r);
            var c = Vector3.Dot(d1, r);
            var bDot = Vector3.Dot(d1, d2);
            var denominator = e - bDot * bDot; // d1 is unit length

            float s, t;
            if (e < 1e-12f)
            {
                t = 0f;
                s = Mathf.Max(0f, -c);
            }
            else
            {
                t = denominator > 1e-9f ? Mathf.Clamp01((f - bDot * c) / denominator) : 0f;
                s = Mathf.Max(0f, bDot * t - c);
                t = Mathf.Clamp01((bDot * s + f) / e);
                s = Mathf.Max(0f, bDot * t - c);
            }

            pointOnRay = ray.origin + d1 * s;
            pointOnSegment = a + d2 * t;
            return Vector3.Distance(pointOnRay, pointOnSegment);
        }
    }
}
