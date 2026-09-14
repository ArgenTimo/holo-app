using System;

namespace Holostudio.Avatar.Baked
{
    /// <summary>
    /// A recorded human check for an import rule the tool cannot verify from data (who and when). Used only where
    /// <c>docs/03-avatar-baked.md</c> §3.8 names a rule that is not machine-checkable; see the validator for which.
    /// </summary>
    [Serializable]
    public sealed class ImportAttestation
    {
        public bool confirmed;
        public string by;
        public string date;

        public bool IsComplete => confirmed && !string.IsNullOrWhiteSpace(by) && !string.IsNullOrWhiteSpace(date);
    }
}
