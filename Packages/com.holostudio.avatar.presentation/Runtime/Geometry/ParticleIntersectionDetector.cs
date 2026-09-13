using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>A particle entering the avatar volume.</summary>
    public readonly struct ParticleHit
    {
        public ParticleHit(Vector3 worldPoint, BodyRegion region, int capsuleIndex)
        {
            WorldPoint = worldPoint;
            Region = region;
            CapsuleIndex = capsuleIndex;
        }

        public Vector3 WorldPoint { get; }
        public BodyRegion Region { get; }

        /// <summary>Index into the avatar's <see cref="DerivedOutputs.Colliders"/>.</summary>
        public int CapsuleIndex { get; }
    }

    /// <summary>
    /// Detects particles entering body capsules. Reports an entry once per particle, not every frame it stays inside,
    /// so a raindrop crossing the avatar is one event (04 §4.3 rule against noise).
    /// </summary>
    public sealed class ParticleIntersectionDetector
    {
        private readonly List<WorldCapsule> _world = new List<WorldCapsule>();
        private HashSet<uint> _inside = new HashSet<uint>();
        private HashSet<uint> _next = new HashSet<uint>();

        /// <param name="capsules">The avatar's colliders, bone-local.</param>
        /// <param name="positions">World positions of alive particles.</param>
        /// <param name="ids">Stable per-particle identifiers (for a ParticleSystem, <c>randomSeed</c>).</param>
        /// <param name="count">Number of valid entries.</param>
        /// <param name="hits">Receives entries this frame; cleared first.</param>
        public void Detect(IReadOnlyList<BodyCapsule> capsules, IReadOnlyList<Vector3> positions, IReadOnlyList<uint> ids,
            int count, List<ParticleHit> hits)
        {
            if (capsules == null) throw new ArgumentNullException(nameof(capsules));
            hits.Clear();
            _next.Clear();
            CapsuleMath.ToWorld(capsules, _world);

            for (var i = 0; i < count; i++)
            {
                var found = CapsuleMath.FindContaining(positions[i], _world);
                if (found < 0) continue;

                _next.Add(ids[i]);
                if (_inside.Contains(ids[i])) continue;

                var capsule = _world[found];
                hits.Add(new ParticleHit(positions[i], capsule.Region, capsule.Index));
            }

            var swap = _inside;
            _inside = _next;
            _next = swap;
        }

        public void Reset() => _inside.Clear();
    }
}
