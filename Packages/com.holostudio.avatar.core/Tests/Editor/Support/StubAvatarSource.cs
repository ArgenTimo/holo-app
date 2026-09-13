using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Holostudio.Avatar.Core.Tests
{
    /// <summary>A character the stub source can build.</summary>
    internal sealed class StubCharacter
    {
        public StubCharacter(string id, string[] outfits, string[] poses, params Capability[] capabilities)
        {
            Id = new CharacterId(id);
            Outfits = outfits.Select(o => new OutfitId(o)).ToArray();
            Poses = poses.Select(p => new PoseId(p)).ToArray();
            Capabilities = capabilities;
        }

        public CharacterId Id { get; }
        public OutfitId[] Outfits { get; }

        /// <summary>The first pose is the default; others are reachable only with pose.library.</summary>
        public PoseId[] Poses { get; }

        public Capability[] Capabilities { get; }
    }

    /// <summary>
    /// A second avatar source for tests (seed of T-CAP-2). Deliberately not the baked implementation: it builds a
    /// procedural humanoid and declares whatever capability set each character is given.
    /// </summary>
    internal sealed class StubAvatarSource : IAvatarSource
    {
        public static readonly AvatarSourceId SourceId = new AvatarSourceId("stub");

        private readonly Dictionary<CharacterId, StubCharacter> _characters;

        public StubAvatarSource(params StubCharacter[] characters)
        {
            _characters = characters.ToDictionary(c => c.Id);
        }

        public AvatarSourceId Id => SourceId;

        private readonly List<StubAvatarControl> _controls = new List<StubAvatarControl>();

        /// <summary>
        /// Test control for an instance this source created. Tests reach stub-only operations through this handle,
        /// never by casting the avatar to its concrete type (I1 applies to tests too).
        /// </summary>
        public StubAvatarControl ControlFor(IAvatarInstance avatar) =>
            _controls.Single(control => ReferenceEquals(control.Instance, avatar));

        public ResolveResult Resolve(AvatarReference reference)
        {
            if (reference == null) return ResolveResult.Failed(ResolveStatus.ContentUnavailable);
            if (reference.Source != Id) return ResolveResult.Failed(ResolveStatus.SourceMismatch);
            if (!_characters.TryGetValue(reference.Character, out var character)) return ResolveResult.Failed(ResolveStatus.UnknownCharacter);
            if (!character.Outfits.Contains(reference.Outfit)) return ResolveResult.Failed(ResolveStatus.UnknownOutfit);

            var instance = new StubAvatarInstance(character, reference);
            if (!instance.AcceptsPose(reference.Pose))
            {
                instance.Dispose();
                return ResolveResult.Failed(ResolveStatus.PoseRejected);
            }

            _controls.Add(new StubAvatarControl(instance));
            return ResolveResult.Resolved(instance);
        }

        public void DisposeAll()
        {
            foreach (var control in _controls) control.Instance.Dispose();
            _controls.Clear();
        }
    }

    /// <summary>Stub-only operations a test needs: completing asynchronous work and driving texture blink.</summary>
    internal sealed class StubAvatarControl
    {
        private readonly StubAvatarInstance _instance;

        public StubAvatarControl(StubAvatarInstance instance)
        {
            _instance = instance;
        }

        public IAvatarInstance Instance => _instance;

        public void CompletePendingChange() => _instance.CompletePendingChange();

        public void SetEyesClosed(bool closed) => _instance.SetEyesClosed(closed);
    }

    internal sealed class StubAvatarInstance : IAvatarInstance
    {
        private readonly StubCharacter _character;
        private readonly ProceduralHumanoid _humanoid;
        private readonly CapabilitySet _capabilities;
        private readonly Dictionary<Type, IAvatarFacet> _facets = new Dictionary<Type, IAvatarFacet>();
        private readonly StubSurface _surface;
        private bool _disposed;

        public StubAvatarInstance(StubCharacter character, AvatarReference reference)
        {
            _character = character;
            _capabilities = new CapabilitySet(character.Capabilities);
            _humanoid = ProceduralHumanoid.Build(character.Id.Value);
            _surface = new StubSurface(_humanoid);
            Reference = reference;

            if (_capabilities.Has(Core.Capabilities.MaterialSkinTint))
                _facets.Add(typeof(IMaterialSkinTintFacet), new StubSkinTint());

            Outputs = new DerivedOutputs(
                new AvatarDimensions(_humanoid.TotalHeightM, _humanoid.ShoulderWidthM),
                _humanoid.Capsules);
        }

        public AvatarReference Reference { get; private set; }
        public ICapabilitySet Capabilities => _capabilities;
        public Transform Root => _humanoid.Root.transform;
        public AvatarActivity Activity { get; private set; }
        public AvatarFault Fault => AvatarFault.None;
        public event Action<IAvatarInstance> StateChanged;
        public DerivedOutputs Outputs { get; }
        public IReadOnlyList<IAvatarSurface> Surfaces => new IAvatarSurface[] { _surface };

        public ProceduralHumanoid Humanoid => _humanoid;

        public bool AcceptsPose(PoseId pose) =>
            _capabilities.Has(Core.Capabilities.PoseLibrary) ? _character.Poses.Contains(pose) : pose == _character.Poses[0];

        public ApplyResult Apply(AvatarReference target)
        {
            if (_disposed || target == null) return ApplyResult.Rejected;
            if (target.Source != Reference.Source || target.Character != Reference.Character) return ApplyResult.RequiresNewInstance;
            if (target.IsReadOnly) return ApplyResult.Rejected;
            if (target.Outfit == Reference.Outfit && target.Pose == Reference.Pose
                && Nullable.Equals(target.Parameters, Reference.Parameters))
                return ApplyResult.Unchanged;
            if (!_character.Outfits.Contains(target.Outfit) || !AcceptsPose(target.Pose)) return ApplyResult.Rejected;

            var outfitChanged = target.Outfit != Reference.Outfit;
            Reference = target;
            if (outfitChanged) Activity |= AvatarActivity.ChangingOutfit;
            StateChanged?.Invoke(this);
            return ApplyResult.Accepted;
        }

        /// <summary>Test control: finishes a pending outfit change.</summary>
        public void CompletePendingChange()
        {
            Activity &= ~AvatarActivity.ChangingOutfit;
            StateChanged?.Invoke(this);
        }

        /// <summary>Test control: texture blink through the surface UV offset (03 §3.7).</summary>
        public void SetEyesClosed(bool closed) => _surface.SetOffset(closed ? new Vector2(0f, 0.5f) : Vector2.zero);

        public bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet
        {
            if (!_disposed && _facets.TryGetValue(typeof(TFacet), out var found))
            {
                facet = (TFacet)found;
                return true;
            }

            facet = null;
            return false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _humanoid.Destroy();
        }

        private sealed class StubSurface : IAvatarSurface
        {
            private readonly ProceduralHumanoid _humanoid;
            private Vector2 _offset;

            public StubSurface(ProceduralHumanoid humanoid)
            {
                _humanoid = humanoid;
            }

            public Renderer Renderer => _humanoid.Renderer;
            public int SubmeshIndex => 0;
            public Material SourceMaterial => _humanoid.Material;
            public Texture Albedo => _humanoid.Albedo;
            public Vector4 AlbedoScaleOffset => new Vector4(1f, 1f, _offset.x, _offset.y);
            public Color BaseColor => Color.white;

            public void SetOffset(Vector2 offset) => _offset = offset;
        }

        private sealed class StubSkinTint : IMaterialSkinTintFacet
        {
            private float _tint;

            public float Tint
            {
                get => _tint;
                set => _tint = Mathf.Clamp01(value);
            }
        }
    }
}
