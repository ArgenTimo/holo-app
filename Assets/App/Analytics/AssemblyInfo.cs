using System.Runtime.CompilerServices;

// The list of event names is internal: callers track through the named fields. Tests check the list against 09 §9.1.
[assembly: InternalsVisibleTo("Holostudio.App.Analytics.Tests")]

// The sandbox tests walk the composed application and check what it actually emitted against the schema, which needs the
// declared property set of an event. Test assemblies only: nothing shipping reads the schema by name.
[assembly: InternalsVisibleTo("Holostudio.App.Dev.Tests")]
