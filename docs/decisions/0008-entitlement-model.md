# 0008 — Entitlement model: SKU-only ownership, channel as data

Date: 2026-09-15 · Status: accepted, tier 1 within `app.commerce`; touches irreversible decision 2, flagged

## Context

`07` §7.1 fixes the principle — one service, channel is an attribute of the
transaction — but not the mechanics: idempotency, bundles, the free tier, or how a
new channel is added.

## Decision

- **Ownership reads SKUs only.** An SKU is owned if it is free tier, has a grant, or
  is contained (transitively) in a granted bundle. The channel is stored and never
  consulted; a test guards that `Owns` does not reference it.
- **Channel is an open identifier** (`ChannelId`, a string struct with well-known
  values), not an enum. A new channel is a value, not a code path.
- **Idempotency key is (channel, transaction id).** Re-reporting a transaction —
  retried receipts, restore — changes nothing. The same id in two channels is two
  transactions.
- **SKU catalog is data** (`skus.json`): kind, free tier, bundle contents. A bundle
  naming an undefined SKU is skipped. Prices and regional pricing stay store
  configuration and are not modelled.
- **A grant is never dropped.** Grants for SKUs missing from the catalog are kept
  in the store and grant nothing until the SKU returns.

## Alternatives rejected

- **Per-channel receipt validation deciding ownership** — exactly what `07` §7.1
  forbids; adding the web channel would rewrite monetisation.
- **Bundles expanded into separate grants at purchase.** Loses the purchase as a
  unit (refunds, analytics) and duplicates records.
- **Free tier as synthetic grants on first launch.** Changing which characters are
  free would then require migrating every account.

## Not decided — needs the owner before S5 billing

- **Refunds and revocation.** Nothing in `07` says whether a refunded transaction
  removes ownership, and how it interacts with a bundle already used.
- **Account linking.** `07` §7.1 requires restore before account linkage; merging an
  anonymous installation's grants into an account on sign-in is not specified.
- **Server of record.** Only the store interface and an in-memory store exist; the
  server is an external service.
