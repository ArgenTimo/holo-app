using UnityEngine;

namespace Holostudio.Avatar.Baked
{
    /// <summary>
    /// Aims neck, head and eyes toward a target with clamped, smoothed yaw and pitch (03 §3.6). Applied after the pose and
    /// idle layers each frame, so it never accumulates.
    /// </summary>
    internal sealed class GazeSolver
    {
        private readonly GazeSettings _settings;
        private float _yaw;
        private float _pitch;
        private float _weight;

        public GazeSolver(GazeSettings settings)
        {
            _settings = settings;
        }

        /// <summary>Current smoothed aim in degrees relative to the character's forward, and blend weight.</summary>
        public float Yaw => _yaw;
        public float Pitch => _pitch;
        public float Weight => _weight;

        public void Apply(Transform root, Transform neck, Transform head, Transform leftEye, Transform rightEye,
            Vector3? target, float deltaTime)
        {
            float desiredYaw = 0f, desiredPitch = 0f, desiredWeight = 0f;
            if (_settings.enabled && target.HasValue && head != null)
            {
                var local = root.InverseTransformDirection(target.Value - head.position);
                if (local.sqrMagnitude > 1e-6f)
                {
                    var yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                    var pitch = -Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
                    desiredWeight = Mathf.Abs(yaw) >= _settings.releaseYawDegrees ? 0f : 1f;
                    desiredYaw = Mathf.Clamp(yaw, -_settings.maxYawDegrees, _settings.maxYawDegrees);
                    desiredPitch = Mathf.Clamp(pitch, -_settings.maxPitchDegrees, _settings.maxPitchDegrees);
                }
            }

            var k = 1f - Mathf.Exp(-Mathf.Max(0f, deltaTime) / _settings.smoothingSeconds);
            _yaw += (desiredYaw - _yaw) * k;
            _pitch += (desiredPitch - _pitch) * k;
            _weight += (desiredWeight - _weight) * k;

            var aim = root.rotation * Quaternion.Euler(_pitch, _yaw, 0f) * Quaternion.Inverse(root.rotation);
            RotatePartially(neck, aim, _settings.neckWeight * _weight);
            RotatePartially(head, aim, _settings.headWeight * _weight);
            RotatePartially(leftEye, aim, _settings.eyeWeight * _weight * 0.5f);
            RotatePartially(rightEye, aim, _settings.eyeWeight * _weight * 0.5f);
        }

        private static void RotatePartially(Transform bone, Quaternion worldDelta, float weight)
        {
            if (bone == null || weight <= 0f) return;
            bone.rotation = Quaternion.Slerp(Quaternion.identity, worldDelta, weight) * bone.rotation;
        }
    }
}
