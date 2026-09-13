using System;
using System.Collections.Generic;

namespace Holostudio.Avatar.Core
{
    /// <summary>A membership query. No count, no enumeration (03 §3.2.1).</summary>
    public interface ICapabilitySet
    {
        bool Has(Capability capability);
    }

    /// <summary>Immutable capability set for implementations. Rejects reserved and unregistered capabilities.</summary>
    public sealed class CapabilitySet : ICapabilitySet
    {
        private readonly HashSet<Capability> _declared;

        public CapabilitySet(IEnumerable<Capability> declared)
        {
            if (declared == null) throw new ArgumentNullException(nameof(declared));

            _declared = new HashSet<Capability>();
            foreach (var capability in declared)
            {
                if (!Capabilities.TryParse(capability.Id, out var registered))
                    throw new ArgumentException($"Capability '{capability.Id}' is not in the registry.", nameof(declared));
                if (!registered.IsDeclarable)
                    throw new ArgumentException($"Capability '{capability.Id}' is reserved and cannot be declared.", nameof(declared));
                _declared.Add(registered);
            }
        }

        public static CapabilitySet Empty { get; } = new CapabilitySet(Array.Empty<Capability>());

        public bool Has(Capability capability) => _declared.Contains(capability);
    }
}
