using System.Runtime.CompilerServices;

// The registry enumeration is internal on purpose (no consumer may iterate capabilities);
// the core tests need it to verify the facet/kind rules over the whole registry.
[assembly: InternalsVisibleTo("Holostudio.Avatar.Core.Tests")]
