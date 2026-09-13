using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;
using UnityEngine;

namespace Holostudio.Avatar.Presentation.Tests
{
    /// <summary>
    /// Minimal <see cref="IAvatarInstance"/> over a procedural humanoid. The presentation layer must work on it exactly as
    /// on any other source (04 §4.1).
    /// </summary>
    internal sealed class TestAvatar : IAvatarInstance
    {
        private readonly ProceduralHumanoid _humanoid;
        private readonly Surface _surface;
        private AvatarActivity _activity;

        public TestAvatar(string name = "test_avatar")
        {
            _humanoid = ProceduralHumanoid.Build(name);
            _surface = new Surface(_humanoid);
            Reference = AvatarReference.Create(new AvatarSourceId("test"), new CharacterId(name), new OutfitId("default"), new PoseId("stand"));
            Outputs = new DerivedOutputs(new AvatarDimensions(_humanoid.TotalHeightM, _humanoid.ShoulderWidthM), _humanoid.Capsules);
        }

        public ProceduralHumanoid Humanoid => _humanoid;
        public AvatarReference Reference { get; }
        public ICapabilitySet Capabilities => CapabilitySet.Empty;
        public Transform Root => _humanoid.Root.transform;
        public AvatarFault Fault => AvatarFault.None;
        public DerivedOutputs Outputs { get; }
        public IReadOnlyList<IAvatarSurface> Surfaces => new IAvatarSurface[] { _surface };
        public event Action<IAvatarInstance> StateChanged;

        public AvatarActivity Activity
        {
            get => _activity;
            set
            {
                _activity = value;
                StateChanged?.Invoke(this);
            }
        }

        public ApplyResult Apply(AvatarReference target) => ApplyResult.Rejected;

        public bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet
        {
            facet = null;
            return false;
        }

        public void Dispose() => _humanoid.Destroy();

        private sealed class Surface : IAvatarSurface
        {
            private readonly ProceduralHumanoid _humanoid;

            public Surface(ProceduralHumanoid humanoid)
            {
                _humanoid = humanoid;
            }

            public Renderer Renderer => _humanoid.Renderer;
            public int SubmeshIndex => 0;
            public Material SourceMaterial => _humanoid.Material;
            public Texture Albedo => _humanoid.Albedo;
            public Vector4 AlbedoScaleOffset => new Vector4(1f, 1f, 0f, 0f);
            public Color BaseColor => Color.white;
        }
    }
}
