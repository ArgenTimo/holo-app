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
