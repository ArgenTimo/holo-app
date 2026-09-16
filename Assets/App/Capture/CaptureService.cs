using System;
using System.Collections.Generic;
using System.IO;
using Holostudio.App.Engagement;
using UnityEngine;

namespace Holostudio.App.Capture
{
    public enum CaptureStatus
    {
        Captured = 0,

        /// <summary>The free daily limit is used up (08 §8.2). The UI offers photo unlock; it never scolds.</summary>
        DailyLimitReached = 1,

        NotReady = 2,
    }

    public sealed class CaptureOutcome
    {
        public CaptureOutcome(CaptureStatus status, Texture2D photo, bool watermarked, int remainingToday, string path)
        {
            Status = status;
            Photo = photo;
            Watermarked = watermarked;
            RemainingToday = remainingToday;
            Path = path;
        }

        public CaptureStatus Status { get; }

        /// <summary>The finished photo; the caller owns it and destroys it when done.</summary>
        public Texture2D Photo { get; }

        public bool Watermarked { get; }
        public int RemainingToday { get; }

        /// <summary>Where the PNG was written, when saving was requested.</summary>
        public string Path { get; }
    }

    /// <summary>
    /// Renders one frame of the scene for a photo. Separated from the service so the rules around a photo — the daily
    /// limit, the watermark, saving and sharing — are testable without a graphics device.
    /// </summary>
    public interface IFrameRenderer
    {
        Texture2D Render(Camera camera, int width, int height, LayerMask hiddenLayers);
    }

    /// <summary>Renders through the camera into a temporary render texture, with the hidden layers culled.</summary>
    public sealed class CameraFrameRenderer : IFrameRenderer
    {
        public Texture2D Render(Camera camera, int width, int height, LayerMask hiddenLayers)
        {
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var previousTarget = camera.targetTexture;
            var previousMask = camera.cullingMask;
            var previousActive = RenderTexture.active;
            try
            {
                camera.cullingMask = previousMask & ~hiddenLayers.value;
                camera.targetTexture = target;
                camera.Render();

                RenderTexture.active = target;
                var photo = new Texture2D(width, height, TextureFormat.RGBA32, false);
                photo.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                photo.Apply();
                return photo;
            }
            finally
            {
                camera.targetTexture = previousTarget;
                camera.cullingMask = previousMask;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }

    /// <summary>Hands a finished photo to the platform's share sheet. Platform implementations arrive with the app shell.</summary>
    public interface IShareSheet
    {
        /// <summary>Shares a PNG file. Returns false when sharing is unavailable on this platform.</summary>
        bool Share(string pngPath, string mimeType = "image/png");
    }

    /// <summary>Editor and desktop stand-in: records what would have been shared. No intermediate screen (08 §8.2).</summary>
    public sealed class RecordingShareSheet : IShareSheet
    {
        public readonly List<string> Shared = new List<string>();

        public bool Share(string pngPath, string mimeType = "image/png")
        {
            Shared.Add(pngPath);
            return true;
        }
    }

    /// <summary>
    /// Takes the photo: renders the scene without UI, applies the watermark on the free tier, counts it against the
    /// daily allowance and writes a PNG. Sharing goes straight to the system sheet (08 §8.2).
    /// </summary>
    public sealed class CaptureService
    {
        private readonly CaptureAllowance _allowance;
        private readonly WatermarkSettings _watermarkSettings;
        private readonly Texture2D _watermark;
        private readonly IShareSheet _shareSheet;
        private readonly IFrameRenderer _renderer;

        public CaptureService(CaptureAllowance allowance, Texture2D watermark, WatermarkSettings watermarkSettings = null,
            IShareSheet shareSheet = null, IFrameRenderer renderer = null)
        {
            _allowance = allowance ?? throw new ArgumentNullException(nameof(allowance));
            _watermark = watermark;
            _watermarkSettings = watermarkSettings ?? new WatermarkSettings();
            _shareSheet = shareSheet;
            _renderer = renderer ?? new CameraFrameRenderer();
        }

        /// <summary>Layers hidden while the photo is taken: the UI is never in the frame.</summary>
        public LayerMask UiLayers { get; set; } = 1 << 5; // Unity's built-in "UI" layer

        public CaptureOutcome Capture(Camera camera, int width, int height, bool photoUnlocked, string savePath = null)
        {
            if (camera == null) return new CaptureOutcome(CaptureStatus.NotReady, null, false, 0, null);

            var decision = _allowance.Check(photoUnlocked);
            if (!decision.Allowed) return new CaptureOutcome(CaptureStatus.DailyLimitReached, null, true, 0, null);

            var frame = _renderer.Render(camera, Mathf.Max(1, width), Mathf.Max(1, height), UiLayers);
            if (frame == null) return new CaptureOutcome(CaptureStatus.NotReady, null, false, 0, null);
            Texture2D photo;
            if (decision.Watermarked)
            {
                photo = PhotoComposer.Compose(frame, _watermark, _watermarkSettings);
                UnityEngine.Object.DestroyImmediate(frame);
            }
            else
            {
                photo = frame;
            }

            var taken = _allowance.Capture(photoUnlocked);

            string path = null;
            if (!string.IsNullOrEmpty(savePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(savePath));
                File.WriteAllBytes(savePath, photo.EncodeToPNG());
                path = savePath;
            }

            return new CaptureOutcome(CaptureStatus.Captured, photo, decision.Watermarked, taken.RemainingToday, path);
        }

        /// <summary>Straight to the system share sheet; no intermediate screen.</summary>
        public bool Share(CaptureOutcome outcome)
        {
            if (_shareSheet == null || outcome == null || outcome.Status != CaptureStatus.Captured || outcome.Path == null) return false;
            return _shareSheet.Share(outcome.Path);
        }

    }
}
