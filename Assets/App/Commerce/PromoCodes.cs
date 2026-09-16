using System;
using System.Collections.Generic;
using System.Text;
using Holostudio.Avatar.Core.Serialization;

namespace Holostudio.App.Commerce
{
    public enum RedeemStatus
    {
        Redeemed = 0,

        /// <summary>The same code was already applied to this account; nothing changed.</summary>
        AlreadyRedeemed = 1,

        UnknownCode = 2,
        MalformedCode = 3,
    }

    public readonly struct RedeemResult
    {
        public RedeemResult(RedeemStatus status, Sku sku)
        {
            Status = status;
            Sku = sku;
        }

        public RedeemStatus Status { get; }

        /// <summary>What the code granted, when redeemed.</summary>
        public Sku Sku { get; }
    }

    /// <summary>
    /// Resolves a code to the SKU it grants. The local implementation is a stub for development; real codes are
    /// validated by the entitlement server (07 §7.1), which is not built.
    /// </summary>
    public interface IPromoCodeSource
    {
        bool TryResolve(string normalisedCode, out Sku sku);
    }

    /// <summary>Promo codes as data: <c>{"codes_version":1,"codes":{"HOLO-RAIN":"weather_rain"}}</c>.</summary>
    public sealed class LocalPromoCodeSource : IPromoCodeSource
    {
        public const int SupportedVersion = 1;

        private readonly Dictionary<string, Sku> _codes;

        private LocalPromoCodeSource(Dictionary<string, Sku> codes)
        {
            _codes = codes;
        }

        public static LocalPromoCodeSource Parse(string json, out string reason)
        {
            reason = null;
            if (json == null)
            {
                reason = "missing";
                return null;
            }

            if (!JsonScanner.TryScan(json, JsonLimits.Default, out var root, out var error))
            {
                reason = "malformed:" + error.Code;
                return null;
            }

            if (root.Kind != JsonKind.Object || !JsonScanner.TryReadObject(json, root, true, out var members, out _))
            {
                reason = "not_object";
                return null;
            }

            var codes = new Dictionary<string, Sku>(StringComparer.Ordinal);
            string version = null;
            foreach (var member in members)
            {
                if (member.Name == "codes_version" && member.Value.Kind == JsonKind.Number) version = member.Value.Slice(json);
                else if (member.Name == "codes" && member.Value.Kind == JsonKind.Object &&
                         JsonScanner.TryReadObject(json, member.Value, true, out var entries, out _))
                {
                    foreach (var entry in entries)
                    {
                        if (entry.Value.Kind != JsonKind.String) continue;
                        var code = PromoCodeRedeemer.Normalise(entry.Name);
                        if (code != null) codes[code] = new Sku(JsonScanner.DecodeString(json, entry.Value));
                    }
                }
            }

            if (version != SupportedVersion.ToString())
            {
                reason = "version_unsupported";
                return null;
            }

            return new LocalPromoCodeSource(codes);
        }

        public bool TryResolve(string normalisedCode, out Sku sku) => _codes.TryGetValue(normalisedCode, out sku);
    }

    /// <summary>
    /// Applies a promo code as a transaction of the <c>promo</c> channel, so it grants exactly the same rights as any
    /// other channel (07 §7.1) and re-entering the code changes nothing: the code is the transaction id.
    /// </summary>
    public sealed class PromoCodeRedeemer
    {
        private readonly EntitlementService _entitlements;
        private readonly IPromoCodeSource _codes;
        private readonly Func<DateTimeOffset> _clock;

        public PromoCodeRedeemer(EntitlementService entitlements, IPromoCodeSource codes, Func<DateTimeOffset> clock = null)
        {
            _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
            _codes = codes ?? throw new ArgumentNullException(nameof(codes));
            _clock = clock ?? (() => DateTimeOffset.UtcNow);
        }

        public RedeemResult Redeem(string code)
        {
            var normalised = Normalise(code);
            if (normalised == null) return new RedeemResult(RedeemStatus.MalformedCode, default);
            if (!_codes.TryResolve(normalised, out var sku)) return new RedeemResult(RedeemStatus.UnknownCode, default);

            var grant = new EntitlementGrant(_entitlements.Account, sku, ChannelId.Promo, new TransactionId(normalised), _clock());
            switch (_entitlements.Grant(grant))
            {
                case GrantStatus.Granted:
                    return new RedeemResult(RedeemStatus.Redeemed, sku);
                case GrantStatus.AlreadyGranted:
                    return new RedeemResult(RedeemStatus.AlreadyRedeemed, sku);
                default:
                    return new RedeemResult(RedeemStatus.UnknownCode, default);
            }
        }

        /// <summary>
        /// Upper case, without spaces or dashes: users type codes off packaging and screenshots. Null when nothing
        /// usable remains or the input is not a plausible code.
        /// </summary>
        public static string Normalise(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length > 64) return null;
            var builder = new StringBuilder(code.Length);
            foreach (var c in code)
            {
                if (c == ' ' || c == '-' || c == '_' || c == '\t') continue;
                if (c >= 'a' && c <= 'z') builder.Append((char)(c - 32));
                else if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) builder.Append(c);
                else return null;
            }

            return builder.Length == 0 ? null : builder.ToString();
        }
    }
}
