using System;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Once-per-install funnel milestones (09 §9.1 entry funnel). Each is sent once; the flags are persisted with the
    /// rest of the app state, so a reinstall legitimately produces a new funnel.
    /// </summary>
    [Serializable]
    public sealed class FunnelMilestones
    {
        public bool firstPlacementSent;
        public bool firstPhotoSent;
        public bool accountCreatedSent;

        /// <summary>Marks a milestone and returns true the first time only.</summary>
        public bool TryMark(ref bool flag)
        {
            if (flag) return false;
            flag = true;
            return true;
        }
    }
}
