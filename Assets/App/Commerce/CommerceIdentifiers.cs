using System;

namespace Holostudio.App.Commerce
{
    /// <summary>A purchasable item identifier, e.g. <c>char_hc_012</c>.</summary>
    public readonly struct Sku : IEquatable<Sku>
    {
        private readonly string _value;
        public Sku(string value) { _value = value; }
        public string Value => _value ?? string.Empty;
        public bool Equals(Sku other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is Sku other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public static bool operator ==(Sku a, Sku b) => a.Equals(b);
        public static bool operator !=(Sku a, Sku b) => !a.Equals(b);
        public override string ToString() => Value;
    }

    /// <summary>The account that owns entitlements.</summary>
    public readonly struct AccountId : IEquatable<AccountId>
    {
        private readonly string _value;
        public AccountId(string value) { _value = value; }
        public string Value => _value ?? string.Empty;
        public bool Equals(AccountId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is AccountId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public static bool operator ==(AccountId a, AccountId b) => a.Equals(b);
        public static bool operator !=(AccountId a, AccountId b) => !a.Equals(b);
        public override string ToString() => Value;
    }

    /// <summary>
    /// Where a transaction came from. An open set of identifiers, not an enum: a new channel is a new value, never a new
    /// rights system (07 §7.1). Ownership never reads it.
    /// </summary>
    public readonly struct ChannelId : IEquatable<ChannelId>
    {
        public static readonly ChannelId IosIap = new ChannelId("ios_iap");
        public static readonly ChannelId AndroidIap = new ChannelId("android_iap");
        public static readonly ChannelId Web = new ChannelId("web");
        public static readonly ChannelId Promo = new ChannelId("promo");
        public static readonly ChannelId Gift = new ChannelId("gift");

        private readonly string _value;
        public ChannelId(string value) { _value = value; }
        public string Value => _value ?? string.Empty;
        public bool Equals(ChannelId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is ChannelId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value;
    }

    /// <summary>The channel's own transaction identifier. Unique within its channel.</summary>
    public readonly struct TransactionId : IEquatable<TransactionId>
    {
        private readonly string _value;
        public TransactionId(string value) { _value = value; }
        public string Value => _value ?? string.Empty;
        public bool Equals(TransactionId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is TransactionId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value;
    }

    /// <summary>
    /// The record "account owns SKU" (07 §7.1). The channel and transaction describe how it was acquired; they never
    /// affect what it grants.
    /// </summary>
    public sealed class EntitlementGrant
    {
        public EntitlementGrant(AccountId account, Sku sku, ChannelId channel, TransactionId transaction, DateTimeOffset grantedAt)
        {
            if (account.Value.Length == 0) throw new ArgumentException("account is required", nameof(account));
            if (sku.Value.Length == 0) throw new ArgumentException("sku is required", nameof(sku));
            if (channel.Value.Length == 0) throw new ArgumentException("channel is required", nameof(channel));
            if (transaction.Value.Length == 0) throw new ArgumentException("transaction is required", nameof(transaction));

            Account = account;
            Sku = sku;
            Channel = channel;
            Transaction = transaction;
            GrantedAt = grantedAt;
        }

        public AccountId Account { get; }
        public Sku Sku { get; }
        public ChannelId Channel { get; }
        public TransactionId Transaction { get; }
        public DateTimeOffset GrantedAt { get; }

        /// <summary>Idempotency key: a transaction is granted once per channel, however often it is reported.</summary>
        public (ChannelId Channel, TransactionId Transaction) Key => (Channel, Transaction);
    }
}
