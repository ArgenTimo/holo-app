using System;
using System.Collections.Generic;
using UnityEngine;

namespace Holostudio.Avatar.Core
{
    /// <summary>
    /// Marker for a capability-governed output (physics, compliance, bone scale table, measurements). An output type is
    /// a plain structure of values — no methods, callbacks or lazy evaluation — and carries <see cref="GovernedByAttribute"/>
    /// (03 §3.2.5).
    /// </summary>
    public interface IDerivedOutput
    {
    }

    /// <summary>Closed set of body regions for reporting, tests and analytics (03 §3.3.2).</summary>
    public enum BodyRegion
    {
        Head = 0,
        Torso = 1,
        Arms = 2,
        Legs = 3,
    }

    /// <summary>Physical dimensions in metres.</summary>
    public readonly struct AvatarDimensions
    {
        public AvatarDimensions(float totalHeightM, float shoulderWidthM)
        {
            TotalHeightM = totalHeightM;
            ShoulderWidthM = shoulderWidthM;
        }

        public float TotalHeightM { get; }
        public float ShoulderWidthM { get; }
    }

    /// <summary>A capsule in a bone's local space, labelled with a body region. Lengths in metres.</summary>
    public readonly struct BodyCapsule
    {
        public BodyCapsule(BodyRegion region, Transform bone, Vector3 localStart, Vector3 localEnd, float radiusM)
        {
            Region = region;
            Bone = bone;
            LocalStart = localStart;
            LocalEnd = localEnd;
            RadiusM = radiusM;
        }

        public BodyRegion Region { get; }
        public Transform Bone { get; }
        public Vector3 LocalStart { get; }
        public Vector3 LocalEnd { get; }
        public float RadiusM { get; }
    }

    /// <summary>What an avatar reports about itself after it is built (03 §3.3.2).</summary>
    public sealed class DerivedOutputs
    {
        private readonly IDerivedOutput[] _governed;

        public DerivedOutputs(AvatarDimensions dimensions, IReadOnlyList<BodyCapsule> colliders,
            IReadOnlyList<IDerivedOutput> governed = null)
        {
            Dimensions = dimensions;
            Colliders = colliders ?? throw new ArgumentNullException(nameof(colliders));
            _governed = governed == null ? Array.Empty<IDerivedOutput>() : CopyOf(governed);
        }

        /// <summary>Always present.</summary>
        public AvatarDimensions Dimensions { get; }

        /// <summary>Always present; each capsule labelled with a region.</summary>
        public IReadOnlyList<BodyCapsule> Colliders { get; }

        /// <summary>A governed output; present if and only if its capability is declared.</summary>
        public bool TryGet<TOutput>(out TOutput output) where TOutput : IDerivedOutput
        {
            foreach (var candidate in _governed)
            {
                if (candidate is TOutput typed)
                {
                    output = typed;
                    return true;
                }
            }

            output = default;
            return false;
        }

        private static IDerivedOutput[] CopyOf(IReadOnlyList<IDerivedOutput> source)
        {
            var copy = new IDerivedOutput[source.Count];
            for (var i = 0; i < copy.Length; i++) copy[i] = source[i];
            return copy;
        }
    }
}
