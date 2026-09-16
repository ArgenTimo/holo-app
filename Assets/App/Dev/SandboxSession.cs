using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Holostudio.App.Analytics;
using Holostudio.App.Capture;
using Holostudio.App.Catalog;
using Holostudio.App.Commerce;
using Holostudio.App.Engagement;
using Holostudio.App.Shell;
using UnityEngine;

namespace Holostudio.App.Dev
{
    /// <summary>
    /// Composes the shippable modules from the stub data files so the desktop sandbox exercises the real code paths:
    /// catalog, entitlements, collection, daily pulls, capture and promo codes, each reporting to analytics through the
    /// shell bridges. Development only — it reads data from the project folder and keeps everything in memory.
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

        private SandboxSession(CatalogManifest catalog, EntitlementService entitlements, JsonSkuCatalog skus,
            PromoCodeRedeemer promoCodes, DailyPulls pulls, CaptureAllowance allowance, CaptureService capture,
            AnalyticsService analytics, CaptureAnalyticsBridge captureAnalytics, EngagementAnalyticsBridge engagementAnalytics,
            FunnelAnalytics funnel, SessionAnalytics session, PerformanceAnalytics performance,
            ContentSelectionAnalytics contentSelection, AppVersion clientVersion)
        {
            Funnel = funnel;
            Session = session;
            Performance = performance;
            ContentSelection = contentSelection;
            Catalog = catalog;
            Entitlements = entitlements;
            Skus = skus;
            PromoCodes = promoCodes;
            Pulls = pulls;
            Allowance = allowance;
            Capture = capture;
            Analytics = analytics;
            CaptureAnalytics = captureAnalytics;
            EngagementAnalytics = engagementAnalytics;
            ClientVersion = clientVersion;
        }

        public CatalogManifest Catalog { get; }
        public EntitlementService Entitlements { get; }
        public JsonSkuCatalog Skus { get; }
        public PromoCodeRedeemer PromoCodes { get; }
        public DailyPulls Pulls { get; }
        public CaptureAllowance Allowance { get; }
        public CaptureService Capture { get; }
        public AnalyticsService Analytics { get; }
        public CaptureAnalyticsBridge CaptureAnalytics { get; }
        public EngagementAnalyticsBridge EngagementAnalytics { get; }
        public FunnelAnalytics Funnel { get; }
        public SessionAnalytics Session { get; }
        public PerformanceAnalytics Performance { get; }
        public ContentSelectionAnalytics ContentSelection { get; }
        public AppVersion ClientVersion { get; }

        /// <summary>Recent actions, newest last, for the on-screen panel.</summary>
        public IReadOnlyList<string> Log => _log;

        /// <summary>Photo unlock is an ordinary SKU; the sandbox shows what owning it changes.</summary>
        public bool PhotoUnlocked => Entitlements.Owns(new Sku("photo_unlock"));

        public static SandboxSession Create(string assetsRoot, IAnalyticsSink sink = null, IFrameRenderer renderer = null,
            IEngagementClock clock = null, Texture2D watermark = null, System.Random random = null)
        {
            string Read(string relative) => File.ReadAllText(Path.Combine(assetsRoot, relative));

            var diagnostics = new UnityCatalogDiagnostics();
            var catalogResult = CatalogManifestParser.Parse(Read(CatalogPath), new CatalogSession(diagnostics));
            if (catalogResult.Status != CatalogStatus.Loaded)
                throw new InvalidOperationException("stub catalog unavailable: " + catalogResult.Reason);

            var skus = JsonSkuCatalog.Parse(Read(SkuCatalogPath), out var skuReason)
                       ?? throw new InvalidOperationException("stub SKU catalog unavailable: " + skuReason);
            var codes = LocalPromoCodeSource.Parse(Read(PromoCodesPath), out var codeReason)
                        ?? throw new InvalidOperationException("stub promo codes unavailable: " + codeReason);
            var pool = PullPool.Parse(Read(PullPoolPath), out var poolReason)
                       ?? throw new InvalidOperationException("stub pull pool unavailable: " + poolReason);

            var entitlements = new EntitlementService(DevAccount, skus, new InMemoryEntitlementStore());
            var engagementClock = clock ?? new LocalCalendarClock();
            var state = new EngagementState();
            var allowance = new CaptureAllowance(state, engagementClock);
            var analytics = new AnalyticsService(sink ?? new LoggingAnalyticsSink(),
                new AnalyticsContext("editor", Application.version, catalogResult.Manifest.CatalogVersion, SystemInfo.deviceModel));

            // One milestones object for the whole session: first_photo and first_placement are once per install.
            var milestones = new FunnelMilestones();
            Func<DateTimeOffset> wallClock = () => engagementClock.Now;

            return new SandboxSession(
                catalogResult.Manifest,
                entitlements,
                skus,
                new PromoCodeRedeemer(entitlements, codes),
                new DailyPulls(state, engagementClock, pool, random),
                allowance,
                new CaptureService(allowance, watermark, new WatermarkSettings(), new RecordingShareSheet(), renderer),
                analytics,
                new CaptureAnalyticsBridge(analytics, milestones),
                new EngagementAnalyticsBridge(analytics),
                new FunnelAnalytics(analytics, milestones, wallClock),
                new SessionAnalytics(analytics, wallClock),
                new PerformanceAnalytics(analytics),
                new ContentSelectionAnalytics(analytics),
                new AppVersion(0, 1, 0));
        }

        /// <summary>Launch: the funnel's first step and the session clock.</summary>
        public void Begin()
        {
            Funnel.AppOpen();
            Session.BeginSession();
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

        public IReadOnlyList<CollectionItem> Collection() => CollectionModel.Build(Catalog, Entitlements, ClientVersion);

        public void OpenCollection()
        {
            EngagementAnalytics.OnCollectionOpened();
            Note("collection opened");
        }

        public void TapLockedItem(CollectionItem item)
        {
            EngagementAnalytics.OnLockedItemTapped(item);
            Note($"locked item tapped: {item.Id}");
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
            Note(outcome.Status == CaptureStatus.Captured
                ? $"photo{(outcome.Watermarked ? " (watermarked)" : string.Empty)}, {outcome.RemainingToday} free left today"
                : "photo: daily limit reached");
            return outcome;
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
