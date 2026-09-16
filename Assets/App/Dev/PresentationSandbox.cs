using System.Collections;
using System.Collections.Generic;
using Holostudio.App.Shell;
using Holostudio.Avatar.Core;
using Holostudio.Avatar.Presentation;
using UnityEngine;

namespace Holostudio.App.Dev
{
    /// <summary>
    /// Desktop scene for S1: a test character presented as a hologram, with every glitch input triggerable by hand.
    /// Click near the character for touch; weather buttons for particle intersection; buttons simulate the held inputs.
    /// </summary>
    public sealed class PresentationSandbox : MonoBehaviour
    {
        [SerializeField] private GameObject characterPrefab;
        [SerializeField] private PresentationConfig config;
        [SerializeField] private WeatherPreset[] weatherPresets = new WeatherPreset[0];
        [SerializeField] private Camera viewCamera;
        [SerializeField] private RuntimeAnimatorController idleController;

        private DevHumanoidAvatar _avatar;
        private HologramPresenter _presenter;
        private ThermalProducer _thermal;
        private WeatherSystem _weather;
        private SandboxSession _session;
        private PresentationAnalyticsBridge _presentationAnalytics;
        private string _promoCode = "HOLO-RAIN";
        private Vector2 _collectionScroll;
        private bool _showCollection;
        private readonly Queue<string> _log = new Queue<string>();

        private void Start()
        {
            if (characterPrefab == null || config == null)
            {
                Debug.LogError("PresentationSandbox: assign a Humanoid character prefab and a PresentationConfig.");
                enabled = false;
                return;
            }

            var character = Instantiate(characterPrefab);
            character.name = characterPrefab.name;
            var animator = character.GetComponentInChildren<Animator>();
            if (animator != null && idleController != null) animator.runtimeAnimatorController = idleController;

            _avatar = new DevHumanoidAvatar(character, characterPrefab.name);

            _presenter = gameObject.AddComponent<HologramPresenter>();
            _presenter.Initialise(config);
            _presenter.Bind(_avatar);
            _presenter.GlitchBurst += (intensity, input) => Log($"burst {input} {intensity:0.00}");
            _presenter.ModeChanged += mode => Log($"mode {mode}");
            _presenter.DropoutStarted += duration => Log($"dropout {duration * 1000f:0} ms");

            gameObject.AddComponent<TouchProximityProducer>().Configure(_presenter, viewCamera != null ? viewCamera : Camera.main);

            _thermal = gameObject.AddComponent<ThermalProducer>();
            _thermal.Configure(_presenter, ThermalProducer.SignalSource.Simulated);

            _weather = gameObject.AddComponent<WeatherSystem>();
            _weather.Configure(_presenter);
            _weather.Intersected += hit => { if (Random.value < 0.05f) Log($"hit {hit.Region}"); };

            try
            {
                _session = SandboxSession.Create(Application.dataPath);
                _presentationAnalytics = new PresentationAnalyticsBridge(_presenter, _session.Analytics);
                _session.Begin();
            }
            catch (System.Exception e)
            {
                Log("catalog/commerce stubs unavailable: " + e.Message);
            }
        }

        private void Update()
        {
            // Frame time and thermal load are the technical events (09 §9.1); the simulated thermal slider feeds both
            // the glitch and the analytics, so what is reported is what is seen.
            _session?.Tick(Time.unscaledDeltaTime, _thermal != null ? _thermal.SimulatedLevel : 0f);
        }

        private void OnDestroy()
        {
            _presentationAnalytics?.Dispose();
            _session?.End();
            _avatar?.Dispose();
        }

        private void OnGUI()
        {
            if (_presenter == null) return;

            GUILayout.BeginArea(new Rect(10, 10, 260, Screen.height - 20), GUI.skin.box);
            GUILayout.Label("Presentation");
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(_presenter.Mode == PresentationMode.Hologram, "Hologram", GUI.skin.button)) _presenter.Mode = PresentationMode.Hologram;
            if (GUILayout.Toggle(_presenter.Mode == PresentationMode.Solid, "Solid", GUI.skin.button)) _presenter.Mode = PresentationMode.Solid;
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label("Held inputs");
            if (GUILayout.Button("Outfit change (1.5 s)")) StartCoroutine(Hold(AvatarActivity.ChangingOutfit, 1.5f));
            if (GUILayout.Button("Rebuild (2.5 s)")) StartCoroutine(Hold(AvatarActivity.Rebuilding, 2.5f));
            GUILayout.Label($"Thermal (simulated): {_thermal.SimulatedLevel:0.00}");
            _thermal.SimulatedLevel = GUILayout.HorizontalSlider(_thermal.SimulatedLevel, 0f, 1f);

            GUILayout.Space(6);
            GUILayout.Label("Weather");
            foreach (var preset in weatherPresets)
            {
                if (preset == null || !GUILayout.Button(preset.presetId)) continue;
                _weather.Play(preset);
                _session.ContentSelection.OnWeatherApplied(preset.presetId);
            }
            if (GUILayout.Button("Clear weather")) _weather.Stop();

            GUILayout.Space(6);
            var mixer = _presenter.Mixer;
            GUILayout.Label($"touch {mixer.Level(GlitchInputs.TouchProximity):0.00}  particle {mixer.Level(GlitchInputs.ParticleIntersection):0.00}");
            GUILayout.Label($"outfit {mixer.Level(GlitchInputs.OutfitChange):0.00}  rebuild {mixer.Level(GlitchInputs.Rebuild):0.00}");
            GUILayout.Label($"thermal {mixer.Level(GlitchInputs.Thermal):0.00}  idle {mixer.Level(GlitchInputs.IdleFlicker):0.00}");
            GUILayout.Label($"global {mixer.Frame.Global:0.00}  peak {mixer.Frame.Peak:0.00}  points {mixer.Frame.PointCount}");
            GUILayout.Label("Click near the character to touch.");

            GUILayout.Space(6);
            foreach (var line in _log) GUILayout.Label(line);
            GUILayout.EndArea();

            DrawProductPanel();
        }

        /// <summary>Catalog, collection, pulls, promo codes and capture — the product loop without AR.</summary>
        private void DrawProductPanel()
        {
            if (_session == null) return;

            GUILayout.BeginArea(new Rect(Screen.width - 330, 10, 320, Screen.height - 20), GUI.skin.box);
            GUILayout.Label($"Daily pulls: {_session.Pulls.Available}   photo unlock: {(_session.PhotoUnlocked ? "yes" : "no")}");

            if (GUILayout.Button("Pull")) _session.Pull();
            if (GUILayout.Button("Take photo"))
            {
                var outcome = _session.TakePhoto(viewCamera != null ? viewCamera : Camera.main, Screen.width, Screen.height,
                    System.IO.Path.Combine(Application.temporaryCachePath, "holo_photo.png"));
                if (outcome.Photo != null) Destroy(outcome.Photo);
            }

            GUILayout.BeginHorizontal();
            _promoCode = GUILayout.TextField(_promoCode);
            if (GUILayout.Button("Redeem", GUILayout.Width(70))) _session.Redeem(_promoCode);
            GUILayout.EndHorizontal();

            if (GUILayout.Button(_showCollection ? "Hide collection" : "Show collection"))
            {
                _showCollection = !_showCollection;
                if (_showCollection) _session.OpenCollection();
            }

            if (_showCollection)
            {
                _collectionScroll = GUILayout.BeginScrollView(_collectionScroll, GUILayout.Height(220));
                foreach (var item in _session.Collection())
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(item.Owned ? item.Id : "▮ " + item.Id); // silhouette for what is not owned yet
                    if (!item.Owned && item.UnlockedBy.Count > 0 && GUILayout.Button("how to get", GUILayout.Width(90)))
                        _session.TapLockedItem(item);
                    GUILayout.EndHorizontal();
                }

                GUILayout.EndScrollView();
            }

            GUILayout.Space(6);
            foreach (var line in _session.Log) GUILayout.Label(line);
            GUILayout.EndArea();
        }

        private IEnumerator Hold(AvatarActivity activity, float seconds)
        {
            _avatar.Activity |= activity;
            yield return new WaitForSeconds(seconds);
            _avatar.Activity &= ~activity;
        }

        private void Log(string line)
        {
            _log.Enqueue(line);
            while (_log.Count > 8) _log.Dequeue();
        }
    }
}
