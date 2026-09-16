using System;

namespace Holostudio.App.AR
{
    /// <summary>
    /// What the searching screen should say, as a state rather than a sentence: the AR layer carries no copy, and the
    /// shell turns this into words (05 §5.3 requires a visible hint while the user waits).
    ///
    /// Timed from entering AR rather than from launching the app — the wait the user feels starts when the camera
    /// opens, not when the icon is tapped.
    /// </summary>
    public enum PlaneSearchHint
    {
        /// <summary>Up to 4 s. A typical room is found inside this window, so most people read this one and no other.</summary>
        PointAtFloor = 0,

        /// <summary>4 to 12 s. A concrete thing to do, rather than the first message said louder.</summary>
        MoveSlowly = 1,

        /// <summary>
        /// From 12 s. Patience has stopped being the problem, so this asks for different conditions instead. Terminal:
        /// it never changes again and offers nothing to press — the application does not give up on the user's behalf.
        /// </summary>
        ChangeConditions = 2,
    }

    /// <summary>
    /// The thresholds, and the only place they live. Deliberately without any notion of progress: there is none to
    /// report while a room is being scanned, and a progress bar that does not measure anything is worse than none.
    /// </summary>
    public static class PlaneSearchHints
    {
        public static readonly TimeSpan MoveSlowlyAfter = TimeSpan.FromSeconds(4);

        public static readonly TimeSpan ChangeConditionsAfter = TimeSpan.FromSeconds(12);

        /// <summary>The hint for a search that has lasted this long. <paramref name="searching"/> is <c>IArSession.SearchingFor</c>.</summary>
        public static PlaneSearchHint For(TimeSpan searching)
        {
            if (searching >= ChangeConditionsAfter) return PlaneSearchHint.ChangeConditions;
            if (searching >= MoveSlowlyAfter) return PlaneSearchHint.MoveSlowly;
            return PlaneSearchHint.PointAtFloor;
        }
    }
}
