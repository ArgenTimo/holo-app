using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Capture;
using Holostudio.App.Catalog;
using Holostudio.App.Commerce;
using Holostudio.App.Engagement;
using Holostudio.App.Onboarding;
using Holostudio.App.Shell;
using Holostudio.App.Store;
using UnityEngine;

namespace Holostudio.App.Dev
{
    /// <summary>
    /// Composes the shippable modules from the stub data files so the desktop sandbox exercises the real code paths:
    /// onboarding, catalog, entitlements, collection, store and its paywalls, daily pulls, capture and promo codes,
    /// each reporting to analytics through the shell bridges. Development only — it reads data from the project folder
    /// and keeps everything in memory.
    /// </summary>
    public sealed class SandboxSession
    {
        /// <summary>Where the stub data lives, relative to <c>Assets/</c>.</summary>
        public const string CatalogPath = "App/Catalog/Stub/catalog.json";
        public const string SkuCatalogPath = "App/Commerce/Stub/skus.json";
        public const string PromoCodesPath = "App/Commerce/Stub/promo_codes.json";
        public const string PullPoolPath = "App/Engagement/Stub/pull_pool.json";

        private static readonly AccountId DevAccount = new AccountId("dev_local");

        private readonly List<string> _log = new List<string>();

        private SandboxSession()
        {
        }

        public CatalogManifest Catalog { get; private set; }
        public EntitlementService Entitlements { get; private set; }
        public JsonSkuCatalog Skus { get; private set; }
        public PromoCodeRedeemer PromoCodes { get; private set; }
        public DailyPulls Pulls { get; private set; }
        public CaptureAllowance Allowance { get; private set; }
        public CaptureService Capture { get; private set; }
        public AnalyticsService Analytics { get; private set; }
        public CaptureAnalyticsBridge CaptureAnalytics { get; private set; }
        public EngagementAnalyticsBridge EngagementAnalytics { get; private set; }
        public FunnelAnalytics Funnel { get; private set; }
        public SessionAnalytics Session { get; private set; }
        public PerformanceAnalytics Performance { get; private set; }
        public ContentSelectionAnalytics ContentSelection { get; private set; }
        public OnboardingFlow Onboarding { get; private set; }
        public OnboardingAnalyticsBridge OnboardingAnalytics { get; private set; }
        public StoreModel Store { get; private set; }
        public StoreAnalyticsBridge StoreAnalytics { get; private set; }
        public PaywallRouter Paywall { get; private set; }
        public StorePreview Preview { get; private set; }
        public AppVersion ClientVersion { get; private set; }

        /// <summary>The paywall the store was last opened from; the panel shows it so the entry point is visible.</summary>
        public PaywallTrigger? LastPaywall { get; private set; }

        /// <summary>Recent actions, newest last, for the on-screen panel.</summary>
        public IReadOnlyList<string> Log => _log;

        /// <summary>
        /// Everything analytics refused to send: an undeclared property, a value of the wrong type, an unknown event.
        /// Empty is the expected state — each entry is a producer bug that would otherwise ship as a healthy-looking
        /// event with a hole where a property should be.
        /// </summary>
        public IReadOnlyList<string> AnalyticsProblems { get; private set; }

        /// <summary>Photo unlock is an ordinary SKU; the sandbox shows what owning it changes.</summary>
        public bool PhotoUnlocked => Entitlements.Owns(new Sku("photo_unlock"));

        public static SandboxSession Create(string assetsRoot, IAnalyticsSink sink = null, IFrameRenderer renderer = null,
            IEngagementClock clock = null, Texture2D watermark = null, System.Random random = null,
            IWeatherPreview weatherPreview = null)
        {
            string Read(string relative) => File.ReadAllText(Path.Combine(assetsRoot, relative));

            var catalogResult = CatalogManifestParser.Parse(Read(CatalogPath), new CatalogSession(new UnityCatalogDiagnostics()));
            if (catalogResult.Status != CatalogStatus.Loaded)
                throw new InvalidOperationException("stub catalog unavailable: " + catalogResult.Reason);

            var skus = JsonSkuCatalog.Parse(Read(SkuCatalogPath), out var skuReason)
                       ?? throw new InvalidOperationException("stub SKU catalog unavailable: " + skuReason);
            var codes = LocalPromoCodeSource.Parse(Read(PromoCodesPath), out var codeReason)
                        ?? throw new InvalidOperationException("stub promo codes unavailable: " + codeReason);
            var pool = PullPool.Parse(Read(PullPoolPath), out var poolReason)
                       ?? throw new InvalidOperationException("stub pull pool unavailable: " + poolReason);

            var engagementClock = clock ?? new LocalCalendarClock();
            var state = new EngagementState();
            var entitlements = new EntitlementService(DevAccount, skus, new InMemoryEntitlementStore());
            // Analytics drops what it cannot validate and says nothing, so that a broken producer never breaks the
            // application (I7). Right for the product, wrong for a sandbox: here the rejections are collected, shown in
            // the log, and asserted on by the tests.
            var problems = new List<string>();
            SandboxSession session = null;
            var analytics = new AnalyticsService(sink ?? new LoggingAnalyticsSink(),
                new AnalyticsContext("editor", Application.version, catalogResult.Manifest.CatalogVersion, SystemInfo.deviceModel),
                diagnostics: problem =>
                {
                    problems.Add(problem);
                    session?.Note("analytics rejected: " + problem);
                });

            // One milestones object for the whole session: first_photo and first_placement are once per install.
            var milestones = new FunnelMilestones();
            Func<DateTimeOffset> wallClock = () => engagementClock.Now;
            var allowance = new CaptureAllowance(state, engagementClock);
            var storeAnalytics = new StoreAnalyticsBridge(analytics);

            session = new SandboxSession
            {
                AnalyticsProblems = problems,
                Catalog = catalogResult.Manifest,
                Skus = skus,
                Entitlements = entitlements,
                PromoCodes = new PromoCodeRedeemer(entitlements, codes),
                Pulls = new DailyPulls(state, engagementClock, pool, random),
                Allowance = allowance,
                Capture = new CaptureService(allowance, watermark, new WatermarkSettings(), new RecordingShareSheet(), renderer),
                Analytics = analytics,
                CaptureAnalytics = new CaptureAnalyticsBridge(analytics, milestones),
                EngagementAnalytics = new EngagementAnalyticsBridge(analytics),
                Funnel = new FunnelAnalytics(analytics, milestones, wallClock),
                Session = new SessionAnalytics(analytics, wallClock),
                Performance = new PerformanceAnalytics(analytics),
                ContentSelection = new ContentSelectionAnalytics(analytics),
                Store = new StoreModel(skus, entitlements, StubPrices()),
                StoreAnalytics = storeAnalytics,
                Preview = new StorePreview(weatherPreview),
                ClientVersion = new AppVersion(0, 1, 0),
            };

            session.Paywall = new PaywallRouter(storeAnalytics, trigger =>
            {
                session.LastPaywall = trigger;
                session.Note("store opened: " + PaywallTriggers.EntryPoint(trigger));
            });

            // The shipping app offers the two free characters (07 §7.4); the stub catalog has one, so the sandbox
            // offers the first two it finds and says so.
            var starters = catalogResult.Manifest.Characters.Take(OnboardingFlow.StarterCharacterCount)
                .Select(c => c.Id.Value).ToList();
            if (starters.Count == OnboardingFlow.StarterCharacterCount)
            {
                session.Onboarding = new OnboardingFlow(new OnboardingState(), starters, wallClock);
                session.OnboardingAnalytics = new OnboardingAnalyticsBridge(session.Onboarding, session.Funnel);
            }

            return session;
        }

        /// <summary>Development prices. The real ones come from the platform (07 §7.5); nothing here ships.</summary>
        private static IPriceSource StubPrices() => new DeclaredPriceSource()
            .Add("char_dev_tinted", 5.99m)
            .Add("char_dev_paid", 5.99m)
            .Add("outfit_dev_reference_alt", 1.99m)
            .Add("weather_rain", 1.99m)
            .Add("weather_snow", 1.99m)
            .Add("weather_dust", 1.99m)
            .Add("pose_stand_02", 2.99m)
            .Add("photo_unlock", 4.99m)
            .Add("bundle_starter", 9.99m);

        public IReadOnlyList<CollectionItem> Collection() => CollectionModel.Build(Catalog, Entitlements, ClientVersion);

        /// <summary>Launch: the funnel's first step, the session clock and the first onboarding screen.</summary>
        public void Begin()
        {
            Funnel.AppOpen();
            Session.BeginSession();
            if (Onboarding != null)
            {
                Onboarding.Begin();
                OnboardingAnalytics.ReportFirstScreen();
            }

            Note("session started");
        }

        /// <summary>Every frame: frame time and the current thermal level feed the technical events.</summary>
        public void Tick(double deltaSeconds, float thermalLevel) => Performance.Tick(deltaSeconds, thermalLevel);

        /// <summary>Quit or background: close the session, send the partial minute, then deliver everything.</summary>
        public void End()
        {
            Session.EndSession();
            Performance.Flush();
            Analytics.Flush();
            Note("session ended");
        }

        public void OpenCollection()
        {
            EngagementAnalytics.OnCollectionOpened();
            Note("collection opened");
        }

        /// <summary>A tap on a collection row: a silhouette is also a way into the store (08 §8.4).</summary>
        public void TapCollectionItem(CollectionItem item)
        {
            EngagementAnalytics.OnLockedItemTapped(item);
            if (!Paywall.OnCollectionItemTapped(item)) Note($"owned item tapped: {item.Id}");
            else Note($"locked item tapped: {item.Id}");
        }

        /// <summary>
        /// Applying weather the account does not own opens the store instead (07 §7.3). Returns true when the preset may
        /// actually play.
        /// </summary>
        public bool TryApplyWeather(string presetId)
        {
            var sku = new Sku(presetId);
            var owned = !Skus.TryGet(sku, out _) || Entitlements.Owns(sku);
            if (Paywall.OnWeatherLocked(owned)) return false;

            ContentSelection.OnWeatherApplied(presetId);
            Note("weather: " + presetId);
            return true;
        }

        /// <summary>Odds as they would be shown before pulling: computed over what the account does not hold yet.</summary>
        public IReadOnlyList<PullOdds> PullOdds() => Pulls.Odds(IsHeld);

        public PullResult Pull()
        {
            var result = Pulls.Pull(IsHeld);
            EngagementAnalytics.OnPull(result);

            if (result.Status == PullStatus.Pulled)
            {
                // Development shortcut: pool item ids match SKU ids in the stub data. The shipping shell maps them
                // through the catalog instead.
                var sku = new Sku(result.Entry.ItemId);
                if (Skus.TryGet(sku, out _))
                    Entitlements.Grant(new EntitlementGrant(DevAccount, sku, new ChannelId("daily_pull"),
                        new TransactionId("pull_" + Guid.NewGuid().ToString("N")), DateTimeOffset.UtcNow));
                Note($"pull: {result.Entry.ItemId} ({result.Entry.Rarity})");
            }
            else
            {
                Note(result.Status == PullStatus.NothingLeftToWin
                    ? "pull: you have everything in the daily pool"
                    : "pull: none available today");
            }

            return result;
        }

        public RedeemResult Redeem(string code)
        {
            var result = PromoCodes.Redeem(code);
            EngagementAnalytics.OnPromoRedeemed(result);
            Note($"code '{code}': {result.Status}");
            return result;
        }

        public CaptureOutcome TakePhoto(Camera camera, int width, int height, string savePath = null)
        {
            var outcome = Capture.Capture(camera, width, height, PhotoUnlocked, savePath);
            CaptureAnalytics.OnCaptured(outcome);
            if (outcome.Status == CaptureStatus.Captured && Capture.Share(outcome)) CaptureAnalytics.OnShared("system_sheet");

            // The daily limit is a paywall, not a wall (08 §8.2).
            if (!Paywall.OnCaptureBlocked(outcome))
                Note($"photo{(outcome.Watermarked ? " (watermarked)" : string.Empty)}, {outcome.RemainingToday} free left today");
            else
                Note("photo: daily limit reached");

            return outcome;
        }

        /// <summary>Tries a weather preset on before buying it; declining puts back what was playing.</summary>
        public bool PreviewWeather(StoreItem item, string presetId, string currentPresetId = null)
        {
            var started = Preview.PreviewWeather(item, presetId, currentPresetId);
            if (started)
            {
                StoreAnalytics.OnItemPreviewed(item);
                Note("previewing " + presetId);
            }

            return started;
        }

        private bool IsHeld(string itemId)
        {
            var sku = new Sku(itemId);
            return Skus.TryGet(sku, out _) && Entitlements.Owns(sku);
        }

        private void Note(string line)
        {
            _log.Add(line);
            if (_log.Count > 12) _log.RemoveAt(0);
        }

        /// <summary>Sandbox sink: events go to the console so the event model can be watched while playing.</summary>
        private sealed class LoggingAnalyticsSink : IAnalyticsSink
        {
            public void Send(IReadOnlyList<AnalyticsEnvelope> batch)
            {
                foreach (var envelope in batch)
                    Debug.Log($"[analytics] {envelope.Name} {string.Join(" ", envelope.Properties.Select(p => $"{p.Key}={p.Value}"))}");
            }
        }
    }
}
