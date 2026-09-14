using System;
using System.Globalization;

namespace Holostudio.App.Catalog
{
    /// <summary>
    /// Client version for <c>min_app_version</c> gating: <c>MAJOR.MINOR.PATCH</c>, non-negative integers, compared
    /// numerically (decision 0006).
    /// </summary>
    public readonly struct AppVersion : IComparable<AppVersion>, IEquatable<AppVersion>
    {
        public AppVersion(int major, int minor, int patch)
        {
            if (major < 0 || minor < 0 || patch < 0) throw new ArgumentOutOfRangeException(nameof(major), "components must be >= 0");
            Major = major;
            Minor = minor;
            Patch = patch;
        }

        public int Major { get; }
        public int Minor { get; }
        public int Patch { get; }

        public static bool TryParse(string text, out AppVersion version)
        {
            version = default;
            if (string.IsNullOrEmpty(text)) return false;

            var parts = text.Split('.');
            if (parts.Length != 3) return false;

            var numbers = new int[3];
            for (var i = 0; i < 3; i++)
            {
                var part = parts[i];
                if (part.Length == 0 || part.Length > 9 || (part.Length > 1 && part[0] == '0')) return false;
                foreach (var c in part)
                    if (c < '0' || c > '9') return false;
                numbers[i] = int.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture);
            }

            version = new AppVersion(numbers[0], numbers[1], numbers[2]);
            return true;
        }

        public int CompareTo(AppVersion other)
        {
            if (Major != other.Major) return Major.CompareTo(other.Major);
            if (Minor != other.Minor) return Minor.CompareTo(other.Minor);
            return Patch.CompareTo(other.Patch);
        }

        public bool Equals(AppVersion other) => CompareTo(other) == 0;
        public override bool Equals(object obj) => obj is AppVersion other && Equals(other);
        public override int GetHashCode() => (Major * 397 ^ Minor) * 397 ^ Patch;
        public static bool operator <(AppVersion a, AppVersion b) => a.CompareTo(b) < 0;
        public static bool operator >(AppVersion a, AppVersion b) => a.CompareTo(b) > 0;
        public static bool operator <=(AppVersion a, AppVersion b) => a.CompareTo(b) <= 0;
        public static bool operator >=(AppVersion a, AppVersion b) => a.CompareTo(b) >= 0;
        public override string ToString() => $"{Major}.{Minor}.{Patch}";
    }
}
