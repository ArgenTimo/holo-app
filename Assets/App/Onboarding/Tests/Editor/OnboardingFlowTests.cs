using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace Holostudio.App.Onboarding.Tests
{
    // 08 §8.7: three screens before the camera, automatic placement, account after the AR moment, denial is not a dead
    // end. The under-60-seconds target is a measurement, not a wish.
    public sealed class OnboardingFlowTests
    {
        private static readonly string[] Starters = { "hc_free_a", "hc_free_b" };

        private OnboardingState _state;
        private DateTimeOffset _now;
        private OnboardingFlow _flow;
        private List<OnboardingStep> _steps;

        [SetUp]
        public void SetUp()
        {
            _state = new OnboardingState();
            _now = new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
            _flow = new OnboardingFlow(_state, Starters, () => _now);
            _steps = new List<OnboardingStep>();
            _flow.StepChanged += _steps.Add;
        }

        private void WalkToCamera()
        {
            _flow.Begin();
            _flow.ContinueFromWelcome();
            _flow.ChooseCharacter(Starters[0]);
        }

        [Test]
        public void Exactly_three_screens_precede_the_camera()
        {
            WalkToCamera();

            CollectionAssert.AreEqual(
                new[] { OnboardingStep.CharacterChoice, OnboardingStep.CameraPermission },
                _steps,
                "after the welcome screen there are two more, and then the camera: three in total");
            Assert.AreEqual(OnboardingStep.CameraPermission, _flow.Step, "the camera is requested on the third screen");
            Assert.AreEqual(3, OnboardingFlow.ScreensBeforeCamera);
            Assert.IsFalse(_flow.CameraAvailable, "nothing has touched the camera yet");
        }

        [Test]
        public void The_happy_path_ends_at_the_first_photo()
        {
            WalkToCamera();
            _flow.CameraPermissionResult(granted: true);
            _now = _now.AddSeconds(21);
            _flow.AvatarPlaced();
            _flow.PhotoTaken();

            CollectionAssert.AreEqual(
                new[]
                {
                    OnboardingStep.CharacterChoice, OnboardingStep.CameraPermission, OnboardingStep.Placing,
                    OnboardingStep.FirstFrame, OnboardingStep.Done,
                },
                _steps);
            Assert.IsTrue(_state.completed);
            Assert.AreEqual("hc_free_a", _flow.ChosenCharacter);
        }

        [Test]
        public void Time_to_the_character_in_the_room_is_measured_against_the_target()
        {
            WalkToCamera();
            _flow.CameraPermissionResult(granted: true);
            Assert.IsNull(_flow.MetPlacementTarget, "nothing is claimed before it happens");

            _now = _now.AddSeconds(38);
            _flow.AvatarPlaced();

            Assert.AreEqual(38d, _flow.SecondsToPlacement.Value, 1e-6);
            Assert.IsTrue(_flow.MetPlacementTarget.Value);
        }

        [Test]
        public void A_slow_launch_is_reported_as_missing_the_target_not_hidden()
        {
            WalkToCamera();
            _flow.CameraPermissionResult(granted: true);
            _now = _now.AddSeconds(75);
            _flow.AvatarPlaced();

            Assert.IsFalse(_flow.MetPlacementTarget.Value);
            Assert.AreEqual(75d, _flow.SecondsToPlacement.Value, 1e-6);
        }

        [Test]
        public void Refusing_the_camera_leaves_the_app_usable_and_offers_a_way_back()
        {
            WalkToCamera();

            _flow.CameraPermissionResult(granted: false);

            Assert.AreEqual(OnboardingStep.CameraDenied, _flow.Step);
            Assert.IsTrue(_flow.ViewOnly, "browsing still works");
            Assert.IsFalse(_flow.CameraAvailable);

            _flow.RetryCameraPermission();
            Assert.AreEqual(OnboardingStep.CameraPermission, _flow.Step);

            _flow.CameraPermissionResult(granted: true);
            Assert.AreEqual(OnboardingStep.Placing, _flow.Step);
            Assert.IsFalse(_flow.ViewOnly);
        }

        [Test]
        public void A_returning_user_skips_onboarding()
        {
            WalkToCamera();
            _flow.CameraPermissionResult(granted: true);
            _flow.AvatarPlaced();
            _flow.PhotoTaken();

            var second = new OnboardingFlow(_state, Starters, () => _now);
            second.Begin();

            Assert.AreEqual(OnboardingStep.Done, second.Step);
        }

        [Test]
        public void A_reinstall_with_an_account_skips_onboarding_too()
        {
            var fresh = new OnboardingFlow(new OnboardingState(), Starters, () => _now);

            fresh.Begin(hasAccount: true);

            Assert.AreEqual(OnboardingStep.Done, fresh.Step);
        }

        [Test]
        public void The_account_is_never_offered_before_the_ar_moment()
        {
            WalkToCamera();
            Assert.AreEqual(AccountOfferReason.None, _flow.AccountOffer(savingPhoto: true), "still before the camera");

            _flow.CameraPermissionResult(granted: true);
            Assert.AreEqual(AccountOfferReason.None, _flow.AccountOffer(savingPhoto: true), "still looking for a plane");

            _flow.AvatarPlaced();
            Assert.AreEqual(AccountOfferReason.SavingPhoto, _flow.AccountOffer(savingPhoto: true));
            Assert.AreEqual(AccountOfferReason.None, _flow.AccountOffer(savingPhoto: false), "first launch, not saving");
        }

        [Test]
        public void A_second_launch_offers_the_account_without_a_save()
        {
            _flow.Begin();
            _flow.Skip();

            var second = new OnboardingFlow(_state, Starters, () => _now);
            second.Begin();

            Assert.AreEqual(AccountOfferReason.ReturningUser, second.AccountOffer(savingPhoto: false));
        }

        [Test]
        public void Only_one_of_the_two_starter_characters_can_be_chosen()
        {
            _flow.Begin();
            _flow.ContinueFromWelcome();

            Assert.IsFalse(_flow.ChooseCharacter("hc_paid"), "a character that is not on offer");
            Assert.AreEqual(OnboardingStep.CharacterChoice, _flow.Step);

            Assert.IsTrue(_flow.ChooseCharacter(Starters[1]));
            Assert.AreEqual("hc_free_b", _flow.ChosenCharacter);
        }

        [Test]
        public void Onboarding_offers_exactly_two_characters()
        {
            Assert.AreEqual(2, OnboardingFlow.StarterCharacterCount);
            Assert.Throws<ArgumentException>(() => new OnboardingFlow(new OnboardingState(), new[] { "only_one" }));
            Assert.Throws<ArgumentException>(() => new OnboardingFlow(new OnboardingState(), new[] { "a", "b", "c" }));
        }

        [Test]
        public void Steps_cannot_be_taken_out_of_order()
        {
            _flow.Begin();

            _flow.ChooseCharacter(Starters[0]);
            Assert.AreEqual(OnboardingStep.Welcome, _flow.Step, "the choice screen has not been reached");

            _flow.AvatarPlaced();
            Assert.AreEqual(OnboardingStep.Welcome, _flow.Step);

            _flow.PhotoTaken();
            Assert.AreEqual(OnboardingStep.Welcome, _flow.Step);
        }

        [Test]
        public void Skipping_the_suggested_photo_still_completes_onboarding()
        {
            WalkToCamera();
            _flow.CameraPermissionResult(granted: true);
            _flow.AvatarPlaced();

            _flow.Skip();

            Assert.AreEqual(OnboardingStep.Done, _flow.Step);
            Assert.IsTrue(_state.completed);
        }
    }
}
