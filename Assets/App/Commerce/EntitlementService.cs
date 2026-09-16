using System;
using System.Collections.Generic;

namespace Holostudio.App.Commerce
{
    public enum GrantStatus
    {
        Granted = 0,

        /// <summary>This channel's transaction was already recorded; nothing changed. Safe to report again.</summary>
        AlreadyGranted = 1,

        UnknownSku = 2,
        WrongAccount = 3,
    }

    /// <summary>Where grants are recorded. The server of record arrives with accounts (S5); tests use memory.</summary>
    public interface IEntitlementStore
    {
        IReadOnlyList<EntitlementGrant> Load(AccountId account);

        /// <summary>Adds a grant unless its (channel, transaction) key exists. Returns false for a duplicate.</summary>
        bool TryAdd(EntitlementGrant grant);

        /// <summary>Removes a recorded transaction (refund, chargeback). False if it was never recorded.</summary>
        bool TryRemove(ChannelId channel, TransactionId transaction);
    }

    /// <summary>
    /// Refunds arrive as the platform's server-to-server notifications, so intake needs the entitlement server
    /// (07 §7.1). **Not implemented.** The local effect of a refund is <see cref="EntitlementService.Revoke"/>: the
    /// transaction is removed and ownership recomputed from what remains.
    /// </summary>
    public interface IRefundNotifications
    {
        /// <summary>Raised when the platform reports a refunded transaction.</summary>
        event Action<ChannelId, TransactionId> Refunded;
    }

    public sealed class InMemoryEntitlementStore : IEntitlementStore
    {
        private readonly List<EntitlementGrant> _grants = new List<EntitlementGrant>();
        private readonly HashSet<(ChannelId, TransactionId)> _keys = new HashSet<(ChannelId, TransactionId)>();

        public IReadOnlyList<EntitlementGrant> Load(AccountId account) => _grants.FindAll(g => g.Account == account);

        public bool TryAdd(EntitlementGrant grant)
        {
            if (grant == null) throw new ArgumentNullException(nameof(grant));
            if (!_keys.Add(grant.Key)) return false;
            _grants.Add(grant);
            return true;
        }

        public bool TryRemove(ChannelId channel, TransactionId transaction)
        {
            if (!_keys.Remove((channel, transaction))) return false;
            _grants.RemoveAll(g => g.Channel.Equals(channel) && g.Transaction.Equals(transaction));
            return true;
        }
    }

    /// <summary>
    /// The single entitlement service (07 §7.1). Ownership is resolved from SKUs alone: free tier, a grant for the SKU,
    /// or a grant for a bundle containing it. The purchase channel is recorded and never consulted, so every channel
    /// grants identical rights (I5, T-ENT-1). No other module knows what an entitlement is (02 §2.3 rule 5).
    /// </summary>
    public sealed class EntitlementService
    {
        private readonly ISkuCatalog _catalog;
        private readonly IEntitlementStore _store;
        private readonly HashSet<Sku> _owned = new HashSet<Sku>();

        public EntitlementService(AccountId account, ISkuCatalog catalog, IEntitlementStore store)
        {
            if (account.Value.Length == 0) throw new ArgumentException("account is required", nameof(account));
            Account = account;
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            Reload();
        }

        public AccountId Account { get; }

        /// <summary>Raised when the set of owned SKUs changes.</summary>
        public event Action OwnershipChanged;

        public bool Owns(Sku sku)
        {
            if (_catalog.TryGet(sku, out var definition) && definition.FreeTier) return true;
            return _owned.Contains(sku);
        }

        /// <summary>
        /// Whether a catalog item is unlocked: any one of the SKUs that unlock it is owned. An empty list means the item
        /// is free (03 §3.9). This is the only ownership question consumers ask about content.
        /// </summary>
        public bool OwnsAny(IEnumerable<Sku> unlockedBy)
        {
            if (unlockedBy == null) return true;
            var any = false;
            foreach (var sku in unlockedBy)
            {
                any = true;
                if (Owns(sku)) return true;
            }

            return !any;
        }

        /// <summary>
        /// Removes a refunded transaction and recomputes ownership from what remains, so an item unlocked by another
        /// owned SKU stays unlocked (07 §7.1). False if the transaction was not recorded.
        /// </summary>
        public bool Revoke(ChannelId channel, TransactionId transaction)
        {
            if (!_store.TryRemove(channel, transaction)) return false;
            Reload();
            return true;
        }

        public GrantStatus Grant(EntitlementGrant grant)
        {
            if (grant == null) throw new ArgumentNullException(nameof(grant));
            if (grant.Account != Account) return GrantStatus.WrongAccount;
            if (!_catalog.TryGet(grant.Sku, out _)) return GrantStatus.UnknownSku;
            if (!_store.TryAdd(grant)) return GrantStatus.AlreadyGranted;

            if (Expand(grant.Sku)) OwnershipChanged?.Invoke();
            return GrantStatus.Granted;
        }

        /// <summary>Rebuilds ownership from the store: restore after reinstall or on another device (I6).</summary>
        public void Reload()
        {
            var before = new HashSet<Sku>(_owned);
            _owned.Clear();
            foreach (var grant in _store.Load(Account))
                if (_catalog.TryGet(grant.Sku, out _)) Expand(grant.Sku);

            if (!before.SetEquals(_owned)) OwnershipChanged?.Invoke();
        }

        /// <summary>Marks an SKU and, for bundles, everything it contains as owned. Cycle-safe. True if anything was added.</summary>
        private bool Expand(Sku sku)
        {
            var added = false;
            var pending = new Stack<Sku>();
            pending.Push(sku);
            while (pending.Count > 0)
            {
                var next = pending.Pop();
                if (!_owned.Add(next)) continue;
                added = true;
                if (_catalog.TryGet(next, out var definition))
                    foreach (var content in definition.Contents) pending.Push(content);
            }

            return added;
        }
    }
}
