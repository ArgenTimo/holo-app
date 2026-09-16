using System;
using Holostudio.App.Onboarding;

namespace Holostudio.App.Shell
{
    /// <summary>
    /// Reports onboarding into the entry funnel (09 §9.1). The flow itself knows nothing about analytics; the shell
    /// joins them, as with every other module.
    ///
    /// Only the three screens before the camera are <c>onboarding_step</c>: placing, the first frame and the finished
    /// state are not screens the user is shown, and counting them would make the funnel's drop-off meaningless.
    /// </summary>
    public sealed class OnboardingAnalyticsBridge : IDisposable
    {
        private readonly OnboardingFlow _flow;
        private readonly FunnelAnalytics _funnel;
        private OnboardingStep _previous;

        public OnboardingAnalyticsBridge(OnboardingFlow flow, FunnelAnalytics funnel)
        {
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
            _funnel = funnel ?? throw new ArgumentNullException(nameof(funnel));
            _previous = flow.Step;
            _flow.StepChanged += OnStepChanged;
        }

        public void Dispose() => _flow.StepChanged -= OnStepChanged;

        /// <summary>Index of a screen in the funnel, or -1 for a state that is not a screen.</summary>
        public static int ScreenIndex(OnboardingStep step)
        {
            switch (step)
            {
                case OnboardingStep.Welcome: return 0;
                case OnboardingStep.CharacterChoice: return 1;
                case OnboardingStep.CameraPermission: return 2;
                default: return -1;
            }
        }

        /// <summary>Reports the first screen, which no step change announces because the flow starts on it.</summary>
        public void ReportFirstScreen()
        {
            if (_flow.Step == OnboardingStep.Welcome) _funnel.OnboardingStep(ScreenIndex(OnboardingStep.Welcome));
        }

        private void OnStepChanged(OnboardingStep step)
        {
            var index = ScreenIndex(step);
            if (index >= 0) _funnel.OnboardingStep(index);

            // The permission dialog's outcome is the transition out of it, which is also the only place it is known.
            if (_previous == OnboardingStep.CameraPermission)
            {
                if (step == OnboardingStep.Placing) _funnel.CameraPermission("granted");
                else if (step == OnboardingStep.CameraDenied) _funnel.CameraPermission("denied");
            }

            _previous = step;
        }
    }
}
