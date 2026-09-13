namespace Holostudio.Avatar.Core
{
    /// <summary>Outcome category of <see cref="IAvatarSource.Resolve"/>.</summary>
    public enum ResolveStatus
    {
        Resolved = 0,
        SourceMismatch = 1,
        UnknownCharacter = 2,
        UnknownOutfit = 3,
        PoseRejected = 4,
        ContentUnavailable = 5,
    }

    /// <summary>Result of resolving a reference. <see cref="Instance"/> is non-null only when resolved.</summary>
    public readonly struct ResolveResult
    {
        private ResolveResult(ResolveStatus status, IAvatarInstance instance)
        {
            Status = status;
            Instance = instance;
        }

        public ResolveStatus Status { get; }
        public IAvatarInstance Instance { get; }
        public bool IsResolved => Status == ResolveStatus.Resolved;

        public static ResolveResult Resolved(IAvatarInstance instance) =>
            new ResolveResult(ResolveStatus.Resolved, instance ?? throw new System.ArgumentNullException(nameof(instance)));

        public static ResolveResult Failed(ResolveStatus status)
        {
            if (status == ResolveStatus.Resolved)
                throw new System.ArgumentException("a failure needs a failure status", nameof(status));
            return new ResolveResult(status, null);
        }
    }

    /// <summary>
    /// Builds instances for one source. Only shell construction selects a source by id (I1). The returned instance may
    /// still be <see cref="AvatarActivity.Rebuilding"/>; asynchronous failures surface through <see cref="IAvatarInstance.Fault"/>.
    /// </summary>
    public interface IAvatarSource
    {
        AvatarSourceId Id { get; }

        /// <summary>Validates and starts building. Never throws.</summary>
        ResolveResult Resolve(AvatarReference reference);
    }
}
