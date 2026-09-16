using System;
using UnityEngine;

namespace Holostudio.App.AR
{
    /// <summary>Device tier (05 §5.6). Declared from a data table, never inferred by probing at runtime.</summary>
    public enum ArDeviceTier
    {
        /// <summary>No AR support. The application says so at launch and does not pretend to work.</summary>
        Unsupported = 0,

        Low = 1,
        Mid = 2,
        High = 3,
    }

    /// <summary>
    /// What a device is declared to support. Person occlusion and body tracking are declared per device, never
    /// silently degraded: they are absent or markedly worse on most Android hardware (02 §2.1, 05 §5.5).
    /// </summary>
    public readonly struct ArDeviceProfile
    {
        public ArDeviceProfile(ArDeviceTier tier, bool objectOcclusion, bool personOcclusion, bool bodyTracking,
            bool lightEstimation, int particleBudget)
        {
            Tier = tier;
            ObjectOcclusion = objectOcclusion;
            PersonOcclusion = personOcclusion;
            BodyTracking = bodyTracking;
            LightEstimation = lightEstimation;
            ParticleBudget = particleBudget;
        }

        public ArDeviceTier Tier { get; }
        public bool ObjectOcclusion { get; }
        public bool PersonOcclusion { get; }
        public bool BodyTracking { get; }
        public bool LightEstimation { get; }

        /// <summary>Alive particles allowed on this tier (10 §10.1: 200 mid, 400 high).</summary>
        public int ParticleBudget { get; }

        public bool Supported => Tier != ArDeviceTier.Unsupported;

        public static ArDeviceProfile Unsupported { get; } = new ArDeviceProfile(ArDeviceTier.Unsupported, false, false, false, false, 0);

        public static ArDeviceProfile Low { get; } = new ArDeviceProfile(ArDeviceTier.Low, false, false, false, false, 100);

        public static ArDeviceProfile Mid { get; } = new ArDeviceProfile(ArDeviceTier.Mid, true, false, false, true, 200);

        public static ArDeviceProfile High { get; } = new ArDeviceProfile(ArDeviceTier.High, true, true, true, true, 400);
    }

    /// <summary>
    /// Where the profile comes from. The shipping implementation reads a declared table keyed by device model; it never
    /// probes hardware and calls the result a tier (05 §5.6).
    /// </summary>
    public interface IArDeviceProfileSource
    {
        ArDeviceProfile ForThisDevice();
    }

    /// <summary>A profile stated outright: the development and test source, and the shape the real table returns.</summary>
    public sealed class DeclaredProfileSource : IArDeviceProfileSource
    {
        private readonly ArDeviceProfile _profile;

        public DeclaredProfileSource(ArDeviceProfile profile)
        {
            _profile = profile;
        }

        public ArDeviceProfile ForThisDevice() => _profile;
    }

    public enum ArSessionState
    {
        /// <summary>Before <see cref="IArSession.Start"/>.</summary>
        Idle = 0,

        /// <summary>The device is declared unsupported; the session will not run (05 §5.6).</summary>
        Unsupported = 1,

        /// <summary>Running, still looking for a plane.</summary>
        Searching = 2,

        /// <summary>Tracking, at least one plane known.</summary>
        Tracking = 3,

        /// <summary>Tracking lost: the avatar freezes and a hint is shown; it never drifts (05 §5.3).</summary>
        TrackingLost = 4,

        /// <summary>The session failed and is not usable until restarted.</summary>
        Failed = 5,
    }

    public enum ArPlaneKind
    {
        Unknown = 0,
        Floor = 1,
        Table = 2,
        Wall = 3,
    }

    /// <summary>A detected plane. Placement anchors to the plane, not to the hit point (05 §5.2).</summary>
    public readonly struct ArPlane : IEquatable<ArPlane>
    {
        public ArPlane(string id, ArPlaneKind kind, Vector3 centre, Quaternion rotation, Vector2 extents)
        {
            Id = id ?? string.Empty;
            Kind = kind;
            Centre = centre;
            Rotation = rotation;
            Extents = extents;
        }

        public string Id { get; }
        public ArPlaneKind Kind { get; }

        /// <summary>Centre of the plane in world space; its Y is the surface the avatar stands on.</summary>
        public Vector3 Centre { get; }

        public Quaternion Rotation { get; }

        /// <summary>Half-size in metres along the plane's local X and Z.</summary>
        public Vector2 Extents { get; }

        public bool Equals(ArPlane other) => string.Equals(Id, other.Id, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is ArPlane other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);
        public override string ToString() => $"{Kind} plane '{Id}'";
    }

    /// <summary>
    /// Scene lighting from the platform: direction, intensity and colour of the dominant light (05 §5.4). Absent when
    /// the platform does not provide it — the caller falls back to a neutral studio setup rather than inventing values.
    /// </summary>
    public readonly struct ArLightEstimate
    {
        public ArLightEstimate(Vector3 direction, float intensityLumens, Color colour)
        {
            Direction = direction;
            IntensityLumens = intensityLumens;
            Colour = colour;
        }

        public Vector3 Direction { get; }
        public float IntensityLumens { get; }
        public Color Colour { get; }
    }
}
