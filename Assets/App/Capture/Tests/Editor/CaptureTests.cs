using System;
using System.Collections.Generic;
using System.IO;
using Holostudio.App.Engagement;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Holostudio.App.Capture.Tests
{
    // 08 §8.2 capture, watermark and limit; 07 §7.4 free tier.
    // The rules around a photo are tested through a fake renderer: batchmode runs without a graphics device, and the
    // scene's pixels are not what these rules are about. One test covers the real camera path and is skipped when no
    // graphics device exists.
    public sealed class CaptureTests
    {
        private static readonly Color32 Background = new Color32(20, 40, 60, 255);

        private sealed class FakeClock : IEngagementClock
        {
            public int Today { get; set; } = 740000;
            public DateTimeOffset Now { get; set; } = new DateTimeOffset(2026, 9, 15, 9, 0, 0, TimeSpan.Zero);
        }

        private sealed class FakeFrameRenderer : IFrameRenderer
        {
            public readonly List<LayerMask> HiddenLayers = new List<LayerMask>();
            public int Renders;

            public Texture2D Render(Camera camera, int width, int height, LayerMask hiddenLayers)
            {
                Renders++;
                HiddenLayers.Add(hiddenLayers);
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                var pixels = new Color32[width * height];
                for (var i = 0; i < pixels.Length; i++) pixels[i] = Background;
                texture.SetPixels32(pixels);
                texture.Apply();
                return texture;
            }
        }

        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private readonly List<string> _files = new List<string>();
        private FakeClock _clock;
        private FakeFrameRenderer _renderer;
        private EngagementState _state;
        private Camera _camera;
        private Texture2D _watermark;

        [SetUp]
        public void SetUp()
        {
            _clock = new FakeClock();
            _state = new EngagementState();
            _renderer = new FakeFrameRenderer();

            var cameraObject = Own(new GameObject("Capture Camera"));
            _camera = cameraObject.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Background;

            _watermark = Own(new Texture2D(8, 4, TextureFormat.RGBA32, false));
            var pixels = new Color32[8 * 4];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            _watermark.SetPixels32(pixels);
            _watermark.Apply();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in _owned) if (obj != null) UnityEngine.Object.DestroyImmediate(obj);
            _owned.Clear();
            foreach (var file in _files) if (File.Exists(file)) File.Delete(file);
            _files.Clear();
        }

        private T Own<T>(T obj) where T : UnityEngine.Object
        {
            _owned.Add(obj);
            return obj;
        }

        private CaptureService Service(IShareSheet shareSheet = null, IFrameRenderer renderer = null) =>
            new CaptureService(new CaptureAllowance(_state, _clock), _watermark, new WatermarkSettings(), shareSheet,
                renderer ?? _renderer);

        private string TempPng()
        {
            var path = Path.Combine(Path.GetTempPath(), "holo-photo-" + Guid.NewGuid().ToString("N") + ".png");
            _files.Add(path);
            return path;
        }

        [Test]
        public void Free_tier_photo_is_watermarked_and_counts_against_the_daily_limit()
        {
            var outcome = Service().Capture(_camera, 64, 48, photoUnlocked: false);
            Own(outcome.Photo);

            Assert.AreEqual(CaptureStatus.Captured, outcome.Status);
            Assert.IsTrue(outcome.Watermarked);
            Assert.AreEqual(CaptureAllowance.FreePerDay - 1, outcome.RemainingToday);
            Assert.AreEqual(64, outcome.Photo.width);
            Assert.AreEqual(48, outcome.Photo.height);
        }

        [Test]
        public void Watermark_lands_in_the_chosen_corner_and_leaves_the_rest_untouched()
        {
            var outcome = Service().Capture(_camera, 64, 64, photoUnlocked: false);
            Own(outcome.Photo);

            Assert.Greater(outcome.Photo.GetPixel(60, 4).r, Background.r / 255f + 0.2f, "bottom-right carries the watermark");
            Assert.AreEqual(Background.r / 255f, outcome.Photo.GetPixel(3, 60).r, 0.02f, "top-left is untouched");
        }

        [Test]
        public void Photo_unlock_removes_the_watermark_and_the_limit()
        {
            var service = Service();
            for (var i = 0; i < CaptureAllowance.FreePerDay + 3; i++)
            {
                var outcome = service.Capture(_camera, 32, 32, photoUnlocked: true);
                Own(outcome.Photo);
                Assert.AreEqual(CaptureStatus.Captured, outcome.Status);
                Assert.IsFalse(outcome.Watermarked);
                Assert.AreEqual(Background, outcome.Photo.GetPixels32()[0], "an unlocked photo is the frame as rendered");
            }

            var free = service.Capture(_camera, 32, 32, photoUnlocked: false);
            Own(free.Photo);
            Assert.AreEqual(CaptureStatus.Captured, free.Status, "unlocked captures do not spend free ones");
        }

        [Test]
        public void Free_tier_stops_after_five_photos_a_day_and_resumes_tomorrow()
        {
            var service = Service();
            for (var i = 0; i < CaptureAllowance.FreePerDay; i++) Own(service.Capture(_camera, 16, 16, false).Photo);

            var blocked = service.Capture(_camera, 16, 16, photoUnlocked: false);
            Assert.AreEqual(CaptureStatus.DailyLimitReached, blocked.Status);
            Assert.IsNull(blocked.Photo);
            Assert.AreEqual(CaptureAllowance.FreePerDay, _renderer.Renders, "a blocked capture does not render");

            _clock.Today += 1;
            var tomorrow = service.Capture(_camera, 16, 16, photoUnlocked: false);
            Own(tomorrow.Photo);
            Assert.AreEqual(CaptureStatus.Captured, tomorrow.Status);
        }

        [Test]
        public void Interface_layers_are_hidden_for_the_shot()
        {
            var service = Service();
            service.UiLayers = (1 << 5) | (1 << 8);

            Own(service.Capture(_camera, 16, 16, photoUnlocked: true).Photo);

            Assert.AreEqual((1 << 5) | (1 << 8), _renderer.HiddenLayers[0].value);
        }

        [Test]
        public void Saved_photo_is_a_png_and_goes_straight_to_the_share_sheet()
        {
            var sheet = new RecordingShareSheet();
            var service = Service(sheet);
            var path = TempPng();

            var outcome = service.Capture(_camera, 32, 32, photoUnlocked: false, savePath: path);
            Own(outcome.Photo);

            Assert.IsTrue(File.Exists(path));
            CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, ReadHeader(path));
            Assert.IsTrue(service.Share(outcome));
            CollectionAssert.AreEqual(new[] { path }, sheet.Shared);
        }

        [Test]
        public void Sharing_a_photo_that_was_not_saved_does_nothing()
        {
            var sheet = new RecordingShareSheet();
            var service = Service(sheet);
            var outcome = service.Capture(_camera, 16, 16, photoUnlocked: true);
            Own(outcome.Photo);

            Assert.IsFalse(service.Share(outcome));
            CollectionAssert.IsEmpty(sheet.Shared);
        }

        [Test]
        public void Capture_without_a_camera_is_not_ready_rather_than_an_exception()
        {
            Assert.AreEqual(CaptureStatus.NotReady, Service().Capture(null, 16, 16, true).Status);
            Assert.AreEqual(0, _renderer.Renders);
        }

        [Test]
        public void Composer_leaves_the_source_photo_untouched()
        {
            var photo = Own(new Texture2D(16, 16, TextureFormat.RGBA32, false));
            var pixels = new Color32[16 * 16];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(10, 10, 10, 255);
            photo.SetPixels32(pixels);
            photo.Apply();

            var composed = Own(PhotoComposer.Compose(photo, _watermark, new WatermarkSettings()));

            Assert.AreEqual(new Color32(10, 10, 10, 255), photo.GetPixels32()[0]);
            Assert.AreNotSame(photo, composed);
        }

        [Test]
        public void Camera_renderer_produces_a_frame_and_restores_the_camera()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("no graphics device: batchmode runs with -nographics");

            var mask = _camera.cullingMask;
            var photo = Own(new CameraFrameRenderer().Render(_camera, 32, 32, 1 << 5));

            Assert.AreEqual(32, photo.width);
            Assert.AreEqual(mask, _camera.cullingMask);
            Assert.IsNull(_camera.targetTexture);
        }

        private static byte[] ReadHeader(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                var header = new byte[4];
                stream.Read(header, 0, 4);
                return header;
            }
        }
    }
}
