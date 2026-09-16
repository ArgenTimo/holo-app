using System;
using UnityEngine;

namespace Holostudio.App.Capture
{
    public enum WatermarkCorner
    {
        BottomRight,
        BottomLeft,
        TopRight,
        TopLeft,
    }

    [Serializable]
    public sealed class WatermarkSettings
    {
        public WatermarkCorner corner = WatermarkCorner.BottomRight;

        /// <summary>Watermark width as a fraction of the photo width. Legible, never dominant (08 §8.2).</summary>
        [Range(0.05f, 0.5f)] public float widthFraction = 0.22f;

        /// <summary>Margin from the edges, as a fraction of the photo width.</summary>
        [Range(0f, 0.2f)] public float marginFraction = 0.03f;

        [Range(0f, 1f)] public float opacity = 0.8f;
    }

    /// <summary>
    /// Composites the watermark into a captured photo. Pure pixel work: no scene, no camera, so it is testable and
    /// identical on every platform.
    /// </summary>
    public static class PhotoComposer
    {
        /// <summary>Returns a new texture with the watermark drawn in; the source is left untouched.</summary>
        public static Texture2D Compose(Texture2D photo, Texture2D watermark, WatermarkSettings settings)
        {
            if (photo == null) throw new ArgumentNullException(nameof(photo));
            var result = new Texture2D(photo.width, photo.height, TextureFormat.RGBA32, false);
            result.SetPixels32(photo.GetPixels32());
            if (watermark == null || settings == null)
            {
                result.Apply();
                return result;
            }

            var targetWidth = Mathf.Max(1, Mathf.RoundToInt(photo.width * settings.widthFraction));
            var targetHeight = Mathf.Max(1, Mathf.RoundToInt(targetWidth * (float)watermark.height / watermark.width));
            var margin = Mathf.RoundToInt(photo.width * settings.marginFraction);
            var originX = settings.corner == WatermarkCorner.BottomLeft || settings.corner == WatermarkCorner.TopLeft
                ? margin
                : photo.width - targetWidth - margin;
            var originY = settings.corner == WatermarkCorner.BottomLeft || settings.corner == WatermarkCorner.BottomRight
                ? margin
                : photo.height - targetHeight - margin;

            var source = watermark.GetPixels32();
            var destination = result.GetPixels32();
            for (var y = 0; y < targetHeight; y++)
            {
                var destinationY = originY + y;
                if (destinationY < 0 || destinationY >= photo.height) continue;
                var sourceY = Mathf.Min(watermark.height - 1, y * watermark.height / targetHeight);

                for (var x = 0; x < targetWidth; x++)
                {
                    var destinationX = originX + x;
                    if (destinationX < 0 || destinationX >= photo.width) continue;
                    var sourceX = Mathf.Min(watermark.width - 1, x * watermark.width / targetWidth);

                    var mark = source[sourceY * watermark.width + sourceX];
                    var alpha = mark.a / 255f * settings.opacity;
                    if (alpha <= 0f) continue;

                    var index = destinationY * photo.width + destinationX;
                    var under = destination[index];
                    destination[index] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Lerp(under.r, mark.r, alpha)),
                        (byte)Mathf.RoundToInt(Mathf.Lerp(under.g, mark.g, alpha)),
                        (byte)Mathf.RoundToInt(Mathf.Lerp(under.b, mark.b, alpha)),
                        under.a);
                }
            }

            result.SetPixels32(destination);
            result.Apply();
            return result;
        }
    }
}
