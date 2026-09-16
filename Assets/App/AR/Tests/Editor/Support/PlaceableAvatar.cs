using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.App.AR.Tests
{
    /// <summary>A minimal avatar for placement tests: a root transform and a stated height. No mesh, no rig.</summary>
    internal sealed class PlaceableAvatar : IAvatarInstance
    {
        private readonly GameObject _root;

        public PlaceableAvatar(float heightM = 1.75f)
        {
            _root = new GameObject("PlaceableAvatar");
            Outputs = new DerivedOutputs(new AvatarDimensions(heightM, 0.45f), Array.Empty<BodyCapsule>());
            Reference = AvatarReference.Create(new AvatarSourceId("test"), new CharacterId("c"), new OutfitId("o"), new PoseId("p"));
        }

        public AvatarReference Reference { get; }
        public ICapabilitySet Capabilities => CapabilitySet.Empty;
        public Transform Root => _root != null ? _root.transform : null;
        public AvatarFault Fault => AvatarFault.None;
        public DerivedOutputs Outputs { get; }
        public IReadOnlyList<IAvatarSurface> Surfaces => Array.Empty<IAvatarSurface>();
        public event Action<IAvatarInstance> StateChanged;

        public AvatarActivity Activity { get; set; }

        public ApplyResult Apply(AvatarReference target) => ApplyResult.Rejected;

        public bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet
        {
            facet = null;
            return false;
        }

        public void Dispose()
        {
            StateChanged = null;
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
        }
    }
}
