using System.Runtime.CompilerServices;

// The instance type is internal: consumers see IAvatarInstance only (I1). Tests and the editor tools reach internals.
[assembly: InternalsVisibleTo("Holostudio.Avatar.Baked.Tests")]
[assembly: InternalsVisibleTo("Holostudio.Avatar.Baked.Editor")]
