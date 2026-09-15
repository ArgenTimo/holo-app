using System;
using System.Collections.Generic;
using Holostudio.Avatar.Core;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Shell construction: picks the avatar source named by a reference. The only place outside avatar sources that reads
    /// <see cref="AvatarReference.Source"/> (I1). Everything above it receives an <see cref="IAvatarInstance"/>.
    /// </summary>
    public sealed class AvatarSourceRegistry
    {
        private readonly Dictionary<AvatarSourceId, IAvatarSource> _sources = new Dictionary<AvatarSourceId, IAvatarSource>();

        public void Register(IAvatarSource source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (_sources.ContainsKey(source.Id)) throw new ArgumentException($"source '{source.Id.Value}' is already registered", nameof(source));
            _sources.Add(source.Id, source);
        }

        /// <summary>Never throws. An unregistered source is reported as <see cref="ResolveStatus.SourceMismatch"/>.</summary>
        public ResolveResult Resolve(AvatarReference reference)
        {
            if (reference == null) return ResolveResult.Failed(ResolveStatus.ContentUnavailable);
            return _sources.TryGetValue(reference.Source, out var source)
                ? source.Resolve(reference)
                : ResolveResult.Failed(ResolveStatus.SourceMismatch);
        }
    }
}
