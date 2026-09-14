using System.Collections.Generic;
using UnityEngine;

namespace Holostudio.App.Catalog
{
    public interface ICatalogDiagnostics
    {
        /// <summary>A warning with a stable code and a detail that never carries personal data.</summary>
        void Warn(string code, string detail);
    }

    public sealed class UnityCatalogDiagnostics : ICatalogDiagnostics
    {
        public void Warn(string code, string detail) => Debug.LogWarning($"[catalog] {code}: {detail}");
    }

    /// <summary>
    /// Per-session state for catalog loading: unknown capability identifiers are reported once per identifier per
    /// session, not once per entry (03 §3.2.6).
    /// </summary>
    public sealed class CatalogSession
    {
        private readonly HashSet<string> _reportedCapabilities = new HashSet<string>();

        public CatalogSession(ICatalogDiagnostics diagnostics)
        {
            Diagnostics = diagnostics ?? new UnityCatalogDiagnostics();
        }

        public ICatalogDiagnostics Diagnostics { get; }

        internal void ReportIgnoredCapability(string id, bool reserved)
        {
            if (_reportedCapabilities.Add(id))
                Diagnostics.Warn(reserved ? "capability_reserved" : "capability_unknown", id);
        }
    }
}
