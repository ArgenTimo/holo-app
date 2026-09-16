using System;
using System.Linq;
using NUnit.Framework;

namespace Holostudio.App.AR.Tests
{
    // 08 §8.7: three states while the app looks for a floor, timed from entering AR. The last one is terminal.
    public sealed class PlaneSearchHintTests
    {
        [TestCase(0d, PlaneSearchHint.PointAtFloor)]
        [TestCase(2d, PlaneSearchHint.PointAtFloor)]
        [TestCase(3.99d, PlaneSearchHint.PointAtFloor)]
        [TestCase(4d, PlaneSearchHint.MoveSlowly)]
        [TestCase(11.99d, PlaneSearchHint.MoveSlowly)]
        [TestCase(12d, PlaneSearchHint.ChangeConditions)]
        [TestCase(50d, PlaneSearchHint.ChangeConditions)]
        public void Each_threshold_selects_its_message(double seconds, PlaneSearchHint expected)
        {
            Assert.AreEqual(expected, PlaneSearchHints.For(TimeSpan.FromSeconds(seconds)));
        }

        [Test]
        public void The_last_message_never_changes_again()
        {
            // "The application does not give up on the user's behalf": after the third message it says the same thing
            // for as long as the search lasts, rather than escalating into a failure.
            foreach (var seconds in new[] { 12d, 30d, 120d, 3600d })
                Assert.AreEqual(PlaneSearchHint.ChangeConditions, PlaneSearchHints.For(TimeSpan.FromSeconds(seconds)));
        }

        [Test]
        public void Nothing_here_reports_progress()
        {
            // There is no progress to report while a room is scanned, and a bar that measures nothing irritates more
            // than its absence (08 §8.7). The rule is kept by there being nowhere to put such a number.
            var names = typeof(PlaneSearchHints).GetMembers().Select(m => m.Name)
                .Concat(Enum.GetNames(typeof(PlaneSearchHint)))
                .ToList();

            foreach (var word in new[] { "progress", "percent", "fraction", "ratio", "eta", "remaining", "estimate" })
                Assert.IsFalse(names.Any(n => n.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0),
                    $"'{word}' has no place in a search that cannot measure itself");
        }

        [Test]
        public void A_long_search_walks_the_whole_chain_on_the_fake_session()
        {
            var now = new DateTimeOffset(2026, 9, 16, 10, 0, 0, TimeSpan.Zero);
            var session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Mid), () => now);

            session.Start();
            Assert.AreEqual(PlaneSearchHint.PointAtFloor, PlaneSearchHints.For(session.SearchingFor));

            now = now.AddSeconds(5);
            Assert.AreEqual(PlaneSearchHint.MoveSlowly, PlaneSearchHints.For(session.SearchingFor));

            now = now.AddSeconds(45); // fifty seconds in total: the slow room the fake already reproduces
            Assert.AreEqual(PlaneSearchHint.ChangeConditions, PlaneSearchHints.For(session.SearchingFor));

            session.DiscoverPlane();
            Assert.AreEqual(TimeSpan.Zero, session.SearchingFor, "the waiting screen is over, so no hint applies");
        }

        [Test]
        public void The_countdown_starts_at_the_camera_not_at_the_app_icon()
        {
            var now = new DateTimeOffset(2026, 9, 16, 10, 0, 0, TimeSpan.Zero);
            var session = new FakeArSession(new DeclaredProfileSource(ArDeviceProfile.Mid), () => now);

            // Three onboarding screens and a permission dialog happened before AR started; none of it counts here.
            now = now.AddSeconds(30);
            session.Start();

            Assert.AreEqual(PlaneSearchHint.PointAtFloor, PlaneSearchHints.For(session.SearchingFor),
                "the user starts waiting when the camera opens");
        }
    }
}
