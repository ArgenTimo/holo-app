using System;
using Holostudio.App.AR;

namespace Holostudio.App.Shell
{
    public enum LaunchDecision
    {
        /// <summary>The device is declared to support AR: onboarding starts.</summary>
        Proceed = 0,

        /// <summary>The device is not: the application says so and goes no further (05 §5.6).</summary>
        Unsupported = 1,
    }

    /// <summary>
    /// The first decision of a launch, taken before onboarding rather than after it.
    ///
    /// 05 §5.6 requires an unsupported device to be told at launch, and this is respect for the user's time: walking
    /// someone through three screens and a permission dialog only to refuse at the AR moment wastes what they gave.
    /// There is no reduced mode behind this either — letting them browse a store for a feature their device cannot run
    /// creates the expectation that something works.
    /// </summary>
    public static class LaunchGate
    {
        public static LaunchDecision Decide(ArDeviceProfile profile) =>
            profile.Supported ? LaunchDecision.Proceed : LaunchDecision.Unsupported;

        public static LaunchDecision Decide(IArDeviceProfileSource profiles) =>
            Decide((profiles ?? throw new ArgumentNullException(nameof(profiles))).ForThisDevice());
    }
}
