using System.Collections.Generic;
using UnityEngine;

namespace Holostudio.Avatar.Baked
{
    /// <summary>
    /// A pose baked as Humanoid muscle values and applied directly: no IK, no ground adaptation (03 §3.5). Stored in
    /// muscle space so one shared library applies to every character mapped to Unity Humanoid.
    /// </summary>
    [CreateAssetMenu(menuName = "Holostudio/Baked Pose", fileName = "BakedPose")]
    public sealed class BakedPose : ScriptableObject
    {
        public string poseId;
        public Vector3 bodyPosition = new Vector3(0f, 1f, 0f);
        public Quaternion bodyRotation = Quaternion.identity;

        /// <summary>One value per Humanoid muscle (<see cref="HumanTrait.MuscleCount"/>).</summary>
        public float[] muscles = new float[0];

        public bool IsComplete => muscles != null && muscles.Length == HumanTrait.MuscleCount;
    }

    /// <summary>The shared pose library. Each character filters it by its <c>available_poses[]</c>.</summary>
    [CreateAssetMenu(menuName = "Holostudio/Baked Pose Library", fileName = "BakedPoseLibrary")]
    public sealed class BakedPoseLibrary : ScriptableObject
    {
        public List<BakedPose> poses = new List<BakedPose>();

        public bool TryGet(string poseId, out BakedPose pose)
        {
            pose = poses.Find(p => p != null && p.poseId == poseId);
            return pose != null && pose.IsComplete;
        }
    }
}
