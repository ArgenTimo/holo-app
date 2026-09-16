---
doc_id: commerce
depends_on: [architecture]
provides: [entitlements, channels, skus, pricing]
---

# 07 — Commerce

## 7.1 Entitlement service

A single service. An entitlement is the record "account owns SKU". The purchase
channel — platform in-app purchase, web, promo code, gift — is an **attribute of
the transaction**, never a separate rights system.

This is one of the three expensive-to-reverse decisions in `01-product-scope.md`
§1.6. Adding a web channel later to a product whose rights are wired into one
store's receipt validation means rewriting monetisation entirely. The web channel
is not in pre-MVP scope; the contract for it is.

```jsonc
{ "account_id": "...", "sku": "char_hc_012", "channel": "ios_iap",
  "transaction_id": "...", "granted_at": "..." }
```

Rules: entitlement checks live only in `app.commerce`; the catalog returns all
content and is filtered at the shell; restore purchases works before any account
linkage.

Mechanics (decision 0008, `Assets/App/Commerce`):

- An SKU is owned if it is free tier, has a grant, or is contained transitively in
  a granted bundle. Ownership never reads the channel.
- `channel` is an open string identifier; a new channel is a new value.
- A grant is idempotent by (channel, transaction id).
- SKU kinds and bundle contents are data (`skus.json`, `skus_version` 1). Prices
  are store configuration.
- **Free content has exactly one expression**: an empty `unlocked_by[]` on the item
  (`03` §3.9). The SKU catalog has no free flag — two ways to say "free" would
  disagree, and did (decision 0012).
- A grant is never dropped; one for an SKU absent from the catalog grants nothing
  until the SKU returns.

### 7.1.1 Refunds

A refunded transaction **loses its rights**. Otherwise "buy, use, refund, keep" is
found in the first week.

1. The refunded transaction is removed from the record.
2. Ownership is recomputed from the remaining transactions.
3. An item stays available if another owned SKU unlocks it (`03` §3.9
   `unlocked_by[]`). A character from a refunded bundle needs no special case, and
   having used it creates no ownership.

Degradation rules:

- **Saved photos stay.** They are the user's work, not a catalog item.
- **The character record is not deleted.** It points at a character that is now
  locked: show it locked with a way to buy it. Never crash, never silently erase
  what the user configured.
- **No reproachful notification** about a refund.

**Not implemented:** intake of refunds. They arrive as the platform's
server-to-server notifications and need the entitlement server. The local effect is
implemented (`EntitlementService.Revoke`) and the intake point is the empty
`IRefundNotifications`.

**Not yet defined:** merging an anonymous installation's grants into an account,
and the server of record.

## 7.2 Account

Minimal but real. Email or platform provider, purchase sync across devices.

The temptation to ship with local-only storage is strong and wrong: losing
purchases on reinstall produces refunds, angry reviews and support load — and the
reviews stay in the listing permanently, inherited by the full product.

## 7.3 SKUs

| SKU | Price | Notes |
|---|---|---|
| Character | $4.99–7.99 | The core item. Two free, six to eight purchasable |
| Outfit variant — texture | $1.99–2.99 | Near-zero production cost, carries catalog volume |
| Outfit variant — mesh | $2.99–3.99 | Second generation and cleanup cycle |
| Pose pack (8–10 poses) | $2.99 | Validated per character |
| Weather preset | $1.99–2.99 | Rain, snow, steam, dust. Cheapest item to produce, highest share rate |
| Photo unlock | $4.99 | Removes watermark and the daily capture limit, permanently |
| Starter bundle | $9.99 | Two characters + one weather preset + photo unlock, ~35% below separate |

**No subscription.** A subscription in a product with eight characters is not
defensible and would blur hypothesis H3, which is the cleanest test this product
runs: does anyone buy content à la carte, with nothing else in the way.

## 7.4 Free tier

Two characters, one outfit each, twelve poses, unlimited AR placement, idle
animation, hologram presentation with glitch, daily pull, collection screen, five
watermarked photos per day.

The free tier must feel complete rather than crippled. It is the entire
acquisition channel — see `08-engagement.md`.

## 7.5 Regional pricing

Configured from the first release. A meaningful share of the audience is in
regions where US pricing is unreachable; a reasonable anchor is 30–45% of the US
price in low purchasing-power markets. Skipping this loses a fifth to a third of
potential buyers.

## 7.6 Deliberately absent

Subscriptions · consumable currency · gacha with paid pulls · trading ·
marketplace · web checkout. Each belongs to a later stage or a separate legal
entity and none of them help answer H3.
