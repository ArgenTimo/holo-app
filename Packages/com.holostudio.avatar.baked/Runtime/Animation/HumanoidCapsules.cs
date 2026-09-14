using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Baked
{
    /// <summary>Derives region-labelled body capsules and dimensions from a Humanoid skeleton (03 §3.3.2).</summary>
    internal static class HumanoidCapsules
    {
        private struct Spec
        {
            public HumanBodyBones From;
            public HumanBodyBones To;
            public BodyRegion Region;
            public float RadiusAt170;

            public Spec(HumanBodyBones from, HumanBodyBones to, BodyRegion region, float radius)
            {
                From = from;
                To = to;
                Region = region;
                RadiusAt170 = radius;
            }
        }

        private static readonly Spec[] Specs =
        {
            new Spec(HumanBodyBones.Hips, HumanBodyBones.Spine, BodyRegion.Torso, 0.14f),
            new Spec(HumanBodyBones.Spine, HumanBodyBones.Chest, BodyRegion.Torso, 0.13f),
            new Spec(HumanBodyBones.Chest, HumanBodyBones.Neck, BodyRegion.Torso, 0.14f),
            new Spec(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, BodyRegion.Arms, 0.05f),
            new Spec(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, BodyRegion.Arms, 0.04f),
            new Spec(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, BodyRegion.Arms, 0.05f),
            new Spec(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, BodyRegion.Arms, 0.04f),
            new Spec(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, BodyRegion.Legs, 0.075f),
            new Spec(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, BodyRegion.Legs, 0.055f),
            new Spec(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, BodyRegion.Legs, 0.075f),
            new Spec(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, BodyRegion.Legs, 0.055f),
        };

        /// <summary>Neck to top of head as a fraction of standing height, for a head capsule without a head-top bone.</summary>
        private const float HeadAboveBone = 0.07f;

        public static DerivedOutputs Build(Animator animator, Transform root)
        {
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var height = Mathf.Max(0.1f, root.InverseTransformPoint(head.position).y / (1f - HeadAboveBone));
            var scale = height / 1.7f;

            var left = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var right = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var shoulders = Vector3.Distance(root.InverseTransformPoint(left.position), root.InverseTransformPoint(right.position));

            var capsules = new List<BodyCapsule>();
            foreach (var spec in Specs)
            {
                var from = animator.GetBoneTransform(spec.From);
                var to = animator.GetBoneTransform(spec.To);
                if (spec.To == HumanBodyBones.Chest && to == null) to = animator.GetBoneTransform(HumanBodyBones.Neck);
                if (from == null || to == null) continue;
                capsules.Add(new BodyCapsule(spec.Region, from, Vector3.zero, from.InverseTransformPoint(to.position),
                    spec.RadiusAt170 * scale / BoneScale(from, root)));
            }

            var headTop = head.position + root.up * (height * HeadAboveBone * root.lossyScale.y);
            capsules.Add(new BodyCapsule(BodyRegion.Head, head, Vector3.zero, head.InverseTransformPoint(headTop), 0.1f * scale / BoneScale(head, root)));

            return new DerivedOutputs(new AvatarDimensions(height, shoulders), capsules);
        }

        /// <summary>Bone lossy scale relative to the root, so radii stay in root metres on scaled skeletons.</summary>
        private static float BoneScale(Transform bone, Transform root) =>
            Mathf.Max(1e-4f, bone.lossyScale.x / Mathf.Max(1e-4f, root.lossyScale.x));
    }
}
