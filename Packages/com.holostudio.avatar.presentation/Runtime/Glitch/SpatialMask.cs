using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>
    /// The spatial mask, identical to the shader's <c>SpatialTerm</c> in Hologram.shader. Change both or neither.
    /// mask(p) = max over points of weight * saturate(1 - distance / radius)^2.
    /// </summary>
    public static class SpatialMask
    {
        public const int MaxPoints = 4;

        public static float Falloff(float distance, float radius)
        {
            if (radius <= 0f) return 0f;
            var t = Mathf.Clamp01(1f - distance / radius);
            return t * t;
        }

        /// <summary>Weighted spatial term at <paramref name="position"/> (same space as the points).</summary>
        public static float Evaluate(Vector3 position, Vector4[] points, float[] weights, int count)
        {
            var result = 0f;
            for (var i = 0; i < count && i < MaxPoints; i++)
            {
                var point = points[i];
                var value = weights[i] * Falloff(Vector3.Distance(position, point), point.w);
                if (value > result) result = value;
            }

            return result;
        }
    }
}
