using UnityEngine;

namespace Holostudio.Avatar.Presentation
{
    /// <summary>A source of thermal load in [0, 1]. Device thermal state is wired in the AR stage; desktop simulates.</summary>
    public interface IThermalSignal
    {
        float Level { get; }
    }

    /// <summary>Frame-time degradation as thermal load: 0 at the target frame time, 1 at twice it.</summary>
    public sealed class FrameTimeThermalSignal : IThermalSignal
    {
        private readonly float _targetSeconds;
        private readonly float _smoothing;
        private float _average;

        public FrameTimeThermalSignal(float targetFps = 30f, float smoothingSeconds = 2f)
        {
            _targetSeconds = 1f / Mathf.Max(1f, targetFps);
            _smoothing = Mathf.Max(0.01f, smoothingSeconds);
            _average = _targetSeconds;
        }

        public float Level => Mathf.Clamp01((_average - _targetSeconds) / _targetSeconds);

        public void Sample(float deltaTime)
        {
            var k = 1f - Mathf.Exp(-deltaTime / _smoothing);
            _average += (deltaTime - _average) * k;
        }
    }

    /// <summary>
    /// Produces the held input <c>thermal</c> from a simulated slider or from frame time. The mixer applies the slow
    /// follow; this component only reports the raw level.
    /// </summary>
    public sealed class ThermalProducer : MonoBehaviour
    {
        public enum SignalSource
        {
            Simulated = 0,
            FrameTime = 1,
        }

        [SerializeField] private HologramPresenter presenter;
        [SerializeField] private SignalSource source = SignalSource.Simulated;
        [SerializeField, Range(0f, 1f)] private float simulatedLevel;

        private readonly FrameTimeThermalSignal _frameTime = new FrameTimeThermalSignal();

        public float SimulatedLevel
        {
            get => simulatedLevel;
            set => simulatedLevel = Mathf.Clamp01(value);
        }

        public void Configure(HologramPresenter targetPresenter, SignalSource signalSource)
        {
            presenter = targetPresenter;
            source = signalSource;
        }

        private void Update()
        {
            _frameTime.Sample(Time.unscaledDeltaTime);
            if (presenter == null) return;
            presenter.SetThermal(source == SignalSource.Simulated ? simulatedLevel : _frameTime.Level);
        }
    }
}
