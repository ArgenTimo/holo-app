using System;
using System.IO;
using UnityEngine;

namespace Holostudio.App.Catalog
{
    /// <summary>
    /// Stub catalog source (S0): reads a manifest from a text asset or a file. Stands in for remote delivery (S5)
    /// behind <see cref="ICatalogSource"/>. Never compiles a content list into code (02 §2.5).
    /// </summary>
    public sealed class LocalJsonCatalogSource : ICatalogSource
    {
        private readonly Func<byte[]> _read;
        private readonly CatalogSession _session;

        private LocalJsonCatalogSource(Func<byte[]> read, CatalogSession session)
        {
            _read = read;
            _session = session ?? throw new ArgumentNullException(nameof(session));
        }

        public static LocalJsonCatalogSource FromTextAsset(TextAsset asset, CatalogSession session) =>
            new LocalJsonCatalogSource(() => asset != null ? asset.bytes : null, session);

        public static LocalJsonCatalogSource FromFile(string path, CatalogSession session) =>
            new LocalJsonCatalogSource(() => File.Exists(path) ? File.ReadAllBytes(path) : null, session);

        public CatalogLoadResult Load()
        {
            byte[] bytes;
            try
            {
                bytes = _read();
            }
            catch (IOException)
            {
                return CatalogLoadResult.Unavailable("manifest_unreadable");
            }
            catch (UnauthorizedAccessException)
            {
                return CatalogLoadResult.Unavailable("manifest_unreadable");
            }

            if (bytes == null) return CatalogLoadResult.Unavailable("manifest_missing");
            if (!Avatar.Core.Serialization.JsonScanner.TryDecodeUtf8(bytes, out var text, out var error))
                return CatalogLoadResult.Unavailable("manifest_encoding:" + error.Code);

            return CatalogManifestParser.Parse(text, _session);
        }
    }
}
