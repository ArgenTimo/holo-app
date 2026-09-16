using System;
using System.Collections.Generic;

namespace Holostudio.App.Analytics
{
    public enum PropertyType
    {
        String,
        Integer,
        Number,
        Boolean,
    }

    /// <summary>
    /// The event model of 09 §9.1 as an explicit schema: every event and every property it may carry. Anything outside
    /// the schema is dropped before it leaves the device — the mechanism behind "no personal data beyond an account
    /// identifier" (09 §9.3). Property names and units the document leaves open are fixed in decision 0009.
    /// </summary>
    public static class AnalyticsSchema
    {
        private static readonly Dictionary<string, Dictionary<string, PropertyType>> Events =
            new Dictionary<string, Dictionary<string, PropertyType>>(StringComparer.Ordinal);

        // Entry funnel
        public static readonly string AppOpen = Define("app_open");
        public static readonly string OnboardingStep = Define("onboarding_step", ("index", PropertyType.Integer));
        public static readonly string CameraPermission = Define("camera_permission", ("result", PropertyType.String));
        public static readonly string ArPlaneFound = Define("ar_plane_found", ("ms_since_launch", PropertyType.Integer));
        public static readonly string FirstPlacement = Define("first_placement", ("ms_since_launch", PropertyType.Integer));
        public static readonly string FirstPhoto = Define("first_photo");
        public static readonly string AccountCreated = Define("account_created");

        // Engagement
        public static readonly string SessionStart = Define("session_start");
        public static readonly string SessionEnd = Define("session_end", ("duration_s", PropertyType.Number));
        public static readonly string ArSessionDuration = Define("ar_session_duration", ("duration_s", PropertyType.Number));
        public static readonly string CharacterSwitched = Define("character_switched");
        public static readonly string OutfitSwitched = Define("outfit_switched");
        public static readonly string PoseSwitched = Define("pose_switched");
        public static readonly string WeatherApplied = Define("weather_applied", ("preset", PropertyType.String));
        public static readonly string PresentationModeChanged = Define("presentation_mode_changed", ("mode", PropertyType.String));

        // Presentation
        public static readonly string GlitchTriggered = Define("glitch_triggered", ("input", PropertyType.String));
        public static readonly string SolidModeEnabled = Define("solid_mode_enabled");

        // Commerce
        public static readonly string StoreOpened = Define("store_opened", ("entry_point", PropertyType.String));
        public static readonly string ItemPreviewed = Define("item_previewed", ("sku", PropertyType.String));
        public static readonly string PurchaseStarted = Define("purchase_started", ("sku", PropertyType.String));
        public static readonly string PurchaseCompleted = Define("purchase_completed", ("sku", PropertyType.String), ("channel", PropertyType.String));
        public static readonly string PurchaseFailed = Define("purchase_failed", ("sku", PropertyType.String), ("reason", PropertyType.String));
        public static readonly string RestorePurchases = Define("restore_purchases");

        // Collection
        public static readonly string CollectionOpened = Define("collection_opened");
        public static readonly string LockedItemTapped = Define("locked_item_tapped", ("sku", PropertyType.String));
        public static readonly string DailyPull = Define("daily_pull", ("result", PropertyType.String), ("rarity", PropertyType.String));
        public static readonly string PullsAccumulated = Define("pulls_accumulated", ("count", PropertyType.Integer));

        // Virality
        public static readonly string ShareInitiated = Define("share_initiated", ("type", PropertyType.String));
        public static readonly string PhotoExported = Define("photo_exported", ("watermarked", PropertyType.Boolean));
        public static readonly string WatermarkLimitHit = Define("watermark_limit_hit");

        // Technical
        public static readonly string FpsSample = Define("fps_sample",
            ("frame_ms_p50", PropertyType.Number), ("frame_ms_p90", PropertyType.Number), ("frame_ms_p99", PropertyType.Number),
            ("minute", PropertyType.Integer));
        public static readonly string ThermalState = Define("thermal_state", ("state", PropertyType.String));
        public static readonly string ArTrackingLost = Define("ar_tracking_lost");
        public static readonly string AssetDownloadFailed = Define("asset_download_failed", ("reason", PropertyType.String));
        public static readonly string Crash = Define("crash");

        public static bool IsDefined(string eventName) => eventName != null && Events.ContainsKey(eventName);

        public static bool TryGetProperty(string eventName, string property, out PropertyType type)
        {
            type = default;
            return eventName != null && property != null && Events.TryGetValue(eventName, out var properties) &&
                   properties.TryGetValue(property, out type);
        }

        internal static IEnumerable<string> EventNames => Events.Keys;

        /// <summary>
        /// The properties an event declares. Internal like <see cref="EventNames"/> — producers name their properties at
        /// the call site — and exists so a test can check a real walk against the schema rather than against itself.
        /// </summary>
        internal static IEnumerable<string> PropertiesOf(string eventName) =>
            eventName != null && Events.TryGetValue(eventName, out var properties)
                ? (IEnumerable<string>)properties.Keys
                : Array.Empty<string>();

        private static string Define(string name, params (string Name, PropertyType Type)[] properties)
        {
            var map = new Dictionary<string, PropertyType>(StringComparer.Ordinal);
            foreach (var property in properties) map.Add(property.Name, property.Type);
            Events.Add(name, map);
            return name;
        }
    }
}
