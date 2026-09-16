using System;
using System.Collections.Generic;
using UnityEngine;

namespace Holostudio.App.AR
{
    /// <summary>
    /// The AR session without a device. It exists so the whole path — launch, plane search, placement, capture — runs on
    /// a desktop, and so **every failure is reachable**: an unsupported device, a plane that is never found, tracking
    /// lost and recovered, lighting that is unavailable, occlusion the device does not have. A fake that only knows the
    /// happy path would leave the shell to be rewritten when hardware arrives.
    /// </summary>
    public sealed class FakeArSession : IArSession
    {
        private readonly List<ArPlane> _planes = new List<ArPlane>();
        private readonly IArDeviceProfileSource _profiles;
        private readonly Func<DateTimeOffset> _clock;
        private ArSessionState _state = ArSessionState.Idle;
        private DateTimeOffset? _searchingSince;

        /// <summary>
        /// The clock is injected so a test can let a search take a minute without waiting one: a plane that arrives
        /// late is a failure mode of its own, and one that cannot be reproduced cannot be handled.
        /// </summary>
        public FakeArSession(IArDeviceProfileSource profiles = null, Func<DateTimeOffset> clock = null)
        {
            _profiles = profiles ?? new DeclaredProfileSource(ArDeviceProfile.Mid);
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
            Profile = _profiles.ForThisDevice();
        }

        public ArSessionState State
        {
            get => _state;
            private set
            {
                if (_state == value) return;
                _state = value;
                _searchingSince = value == ArSessionState.Searching ? _clock() : (DateTimeOffset?)null;
                StateChanged?.Invoke(value);
            }
        }

        public TimeSpan SearchingFor => _searchingSince == null ? TimeSpan.Zero : _clock() - _searchingSince.Value;

        public ArDeviceProfile Profile { get; private set; }
        public IReadOnlyList<ArPlane> Planes => _planes;
        public ArLightEstimate? Light { get; private set; }
        public bool OcclusionEnabled { get; private set; }

        public event Action<ArSessionState> StateChanged;
        public event Action<ArPlane> PlaneFound;
        public event Action<ArPlane> PlaneUpdated;

        public void Start()
        {
            Profile = _profiles.ForThisDevice();
            if (!Profile.Supported)
            {
                State = ArSessionState.Unsupported;
                return;
            }

            State = _planes.Count > 0 ? ArSessionState.Tracking : ArSessionState.Searching;
        }

        public void Stop()
        {
            OcclusionEnabled = false;
            State = ArSessionState.Idle;
        }

        public bool TryEnableOcclusion()
        {
            if (!Profile.Supported || !Profile.ObjectOcclusion) return false;
            OcclusionEnabled = true;
            return true;
        }

        // ---- scripted behaviour -------------------------------------------------------------------------------

        /// <summary>Reports a detected plane, as the device would.</summary>
        public ArPlane DiscoverPlane(ArPlaneKind kind = ArPlaneKind.Floor, float y = 0f, string id = null)
        {
            var plane = new ArPlane(id ?? "plane_" + (_planes.Count + 1), kind, new Vector3(0f, y, 0f), Quaternion.identity, new Vector2(2f, 2f));
            _planes.Add(plane);
            if (State == ArSessionState.Searching) State = ArSessionState.Tracking;
            PlaneFound?.Invoke(plane);
            return plane;
        }

        /// <summary>
        /// Revises a plane already reported, as the device does while the room is explored: the surface settles, the
        /// extents grow, two planes become one. The plane must have been discovered — silently inventing one here would
        /// let a test pass against a device behaviour that cannot happen.
        /// </summary>
        public ArPlane UpdatePlane(ArPlane plane)
        {
            var index = _planes.FindIndex(known => known.Equals(plane));
            if (index < 0) throw new InvalidOperationException($"plane '{plane.Id}' was never discovered");

            _planes[index] = plane;
            PlaneUpdated?.Invoke(plane);
            return plane;
        }

        /// <summary>Tracking is lost: everything above must freeze rather than drift (05 §5.3).</summary>
        public void LoseTracking()
        {
            if (State == ArSessionState.Tracking || State == ArSessionState.Searching) State = ArSessionState.TrackingLost;
        }

        public void RecoverTracking()
        {
            if (State == ArSessionState.TrackingLost) State = _planes.Count > 0 ? ArSessionState.Tracking : ArSessionState.Searching;
        }

        /// <summary>The session broke and stays broken until restarted.</summary>
        public void Fail() => State = ArSessionState.Failed;

        /// <summary>Sets or removes the light estimate; null is the platform not providing one (05 §5.4).</summary>
        public void SetLight(ArLightEstimate? light) => Light = light;
    }
}
