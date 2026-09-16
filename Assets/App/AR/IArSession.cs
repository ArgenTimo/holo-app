using System;
using System.Collections.Generic;

namespace Holostudio.App.AR
{
    /// <summary>
    /// The AR runtime behind one interface, written as though the device will never arrive: everything above it works
    /// against this and against <c>FakeArSession</c>. AR Foundation lands behind it in S3 (11 §11.1) without the shell
    /// changing.
    ///
    /// Every failure the device can produce is part of the interface, not an exception: unsupported hardware, no plane
    /// found, tracking lost and recovered, lighting unavailable, occlusion unavailable.
    /// </summary>
    public interface IArSession
    {
        ArSessionState State { get; }

        /// <summary>The declared profile of this device (05 §5.6).</summary>
        ArDeviceProfile Profile { get; }

        IReadOnlyList<ArPlane> Planes { get; }

        /// <summary>Null when the platform does not provide an estimate; callers fall back to a neutral setup.</summary>
        ArLightEstimate? Light { get; }

        /// <summary>Object occlusion, where the device is declared to support it.</summary>
        bool OcclusionEnabled { get; }

        event Action<ArSessionState> StateChanged;

        /// <summary>Raised for each newly detected plane, in the order they are found.</summary>
        event Action<ArPlane> PlaneFound;

        /// <summary>
        /// Starts the session. On an unsupported device the state becomes <see cref="ArSessionState.Unsupported"/>
        /// rather than throwing: the caller shows the launch message required by 05 §5.6.
        /// </summary>
        void Start();

        void Stop();

        /// <summary>
        /// Turns occlusion on where the profile declares it. Returns false when the device does not support it — the
        /// caller does not get to assume otherwise (05 §5.5).
        /// </summary>
        bool TryEnableOcclusion();
    }
}
