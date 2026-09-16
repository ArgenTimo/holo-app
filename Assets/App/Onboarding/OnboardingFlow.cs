using System;
using System.Collections.Generic;

namespace Holostudio.App.Onboarding
{
    /// <summary>
    /// Where the user is before the AR moment (08 §8.7). Three screens precede the camera and no more: a one-sentence
    /// welcome, a choice between two characters, and the permission request with its one-line reason.
    /// </summary>
    public enum OnboardingStep
    {
        /// <summary>One sentence and a button. Not a carousel.</summary>
        Welcome = 0,

        /// <summary>Two characters as large cards.</summary>
        CharacterChoice = 1,

        /// <summary>The camera request, with one line saying why.</summary>
        CameraPermission = 2,

        /// <summary>Permission refused: browsing still works and the way to settings is offered. Never a dead end.</summary>
        CameraDenied = 3,

        /// <summary>Camera running, looking for a floor. The avatar is placed automatically on the first one found.</summary>
        Placing = 4,

        /// <summary>The character is in the room, breathing and looking at the camera; a photo is suggested.</summary>
        FirstFrame = 5,

        /// <summary>Onboarding is over; the app is in its normal state.</summary>
        Done = 6,
    }

    /// <summary>Persisted across launches, so a returning user is not walked through onboarding again.</summary>
    [Serializable]
    public sealed class OnboardingState
    {
        public bool completed;
        public string chosenCharacter;
        public int launchCount;
    }

    public enum AccountOfferReason
    {
        None = 0,

        /// <summary>The user is saving a photo — the first moment a lost purchase or photo would hurt.</summary>
        SavingPhoto = 1,

        /// <summary>Second launch onward.</summary>
        ReturningUser = 2,
    }

    /// <summary>
    /// The onboarding state machine (08 §8.7). The AR moment comes before the account, placement needs no tap, and the
    /// time from launch to a character in the room is measured rather than hoped for: the target is under 60 seconds
    /// including this flow and the permission dialog.
    ///
    /// It holds no UI and no analytics; the shell binds both, as it does for the other modules.
    /// </summary>
    public sealed class OnboardingFlow
    {
        /// <summary>Screens shown before the camera is requested: welcome, character choice, permission (08 §8.7).</summary>
        public const int ScreensBeforeCamera = 3;

        /// <summary>The free tier ships two characters to choose between (07 §7.4).</summary>
        public const int StarterCharacterCount = 2;

        public const double TargetSecondsToPlacement = 60d;

        private readonly OnboardingState _state;
        private readonly Func<DateTimeOffset> _clock;
        private DateTimeOffset _launchedAt;

        public OnboardingFlow(OnboardingState state, IReadOnlyList<string> starterCharacters, Func<DateTimeOffset> clock = null)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            StarterCharacters = starterCharacters ?? throw new ArgumentNullException(nameof(starterCharacters));
            if (StarterCharacters.Count != StarterCharacterCount)
                throw new ArgumentException($"onboarding offers exactly {StarterCharacterCount} characters", nameof(starterCharacters));
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
        }

        public IReadOnlyList<string> StarterCharacters { get; }

        public OnboardingStep Step { get; private set; } = OnboardingStep.Welcome;

        /// <summary>Raised on every step change, in order; the shell reports them as onboarding_step.</summary>
        public event Action<OnboardingStep> StepChanged;

        public string ChosenCharacter => _state.chosenCharacter;

        /// <summary>True once the camera may be used: the permission was granted.</summary>
        public bool CameraAvailable { get; private set; }

        /// <summary>Browsing without a camera: the collection and the store still work (08 §8.7).</summary>
        public bool ViewOnly => Step == OnboardingStep.CameraDenied;

        /// <summary>
        /// Seconds from launch to the character standing in the room; null until it happens. This is the in-app value —
        /// what a development panel or a screen can show. The reported metric is <c>first_placement(ms_since_launch)</c>
        /// from the funnel: one number leaves the device, so a report and a screen cannot disagree about it.
        /// </summary>
        public double? SecondsToPlacement { get; private set; }

        /// <summary>Whether the measured time met the target. Null until the character is placed — never assumed.</summary>
        public bool? MetPlacementTarget => SecondsToPlacement.HasValue ? SecondsToPlacement.Value <= TargetSecondsToPlacement : (bool?)null;

        /// <summary>
        /// Starts a launch. A returning user who already completed onboarding goes straight to the app — including
        /// after a reinstall, where the account restores the fact that they have seen it.
        /// </summary>
        public void Begin(bool hasAccount = false)
        {
            _state.launchCount++;
            _launchedAt = _clock();
            SecondsToPlacement = null;

            if (_state.completed || hasAccount)
            {
                _state.completed = true;
                Move(OnboardingStep.Done);
                return;
            }

            Move(OnboardingStep.Welcome);
        }

        public void ContinueFromWelcome()
        {
            if (Step == OnboardingStep.Welcome) Move(OnboardingStep.CharacterChoice);
        }

        /// <summary>Picks one of the two starter characters. An unknown id is refused rather than silently accepted.</summary>
        public bool ChooseCharacter(string characterId)
        {
            if (Step != OnboardingStep.CharacterChoice) return false;

            var known = false;
            foreach (var id in StarterCharacters)
                if (string.Equals(id, characterId, StringComparison.Ordinal)) known = true;
            if (!known) return false;

            _state.chosenCharacter = characterId;
            Move(OnboardingStep.CameraPermission);
            return true;
        }

        /// <summary>The permission dialog's outcome. Refusal leads to view-only, never to a blocked app.</summary>
        public void CameraPermissionResult(bool granted)
        {
            if (Step != OnboardingStep.CameraPermission && Step != OnboardingStep.CameraDenied) return;
            CameraAvailable = granted;
            Move(granted ? OnboardingStep.Placing : OnboardingStep.CameraDenied);
        }

        /// <summary>Asking again after the user has been to settings.</summary>
        public void RetryCameraPermission()
        {
            if (Step == OnboardingStep.CameraDenied) Move(OnboardingStep.CameraPermission);
        }

        /// <summary>
        /// The avatar was placed automatically on the first detected plane — no tap is required for the first
        /// placement (05 §5.3, 08 §8.7). Stamps the measured time to the AR moment.
        /// </summary>
        public void AvatarPlaced()
        {
            if (Step != OnboardingStep.Placing) return;
            SecondsToPlacement = Math.Max(0d, (_clock() - _launchedAt).TotalSeconds);
            Move(OnboardingStep.FirstFrame);
        }

        /// <summary>The suggested first photo was taken: onboarding is over.</summary>
        public void PhotoTaken()
        {
            if (Step != OnboardingStep.FirstFrame) return;
            _state.completed = true;
            Move(OnboardingStep.Done);
        }

        /// <summary>Leaving onboarding without the photo still completes it; the prompt is a suggestion, not a gate.</summary>
        public void Skip()
        {
            if (Step == OnboardingStep.Done) return;
            _state.completed = true;
            Move(OnboardingStep.Done);
        }

        /// <summary>
        /// Whether to offer an account now. Only when the user saves a photo or on a later launch — never before the
        /// AR moment, which is where a sign-up wall costs a large share of the funnel (08 §8.7).
        /// </summary>
        public AccountOfferReason AccountOffer(bool savingPhoto)
        {
            if (Step != OnboardingStep.Done && Step != OnboardingStep.FirstFrame) return AccountOfferReason.None;
            if (savingPhoto) return AccountOfferReason.SavingPhoto;
            return _state.launchCount > 1 ? AccountOfferReason.ReturningUser : AccountOfferReason.None;
        }

        private void Move(OnboardingStep step)
        {
            if (Step == step) return;
            Step = step;
            StepChanged?.Invoke(step);
        }
    }
}
