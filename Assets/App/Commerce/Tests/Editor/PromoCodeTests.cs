using System;
using System.IO;
using NUnit.Framework;

namespace Holostudio.App.Commerce.Tests
{
    // 07 §7.1: a promo code is a transaction of the promo channel, so it grants the same rights as any other channel.
    public sealed class PromoCodeTests
    {
        private static readonly AccountId Account = new AccountId("acc_1");

        private const string SkuCatalogJson = @"{""skus_version"":1,""skus"":[
            {""sku"":""weather_rain"",""kind"":""weather_preset""},
            {""sku"":""char_paid"",""kind"":""character""},
            {""sku"":""bundle_starter"",""kind"":""bundle"",""contents"":[""char_paid"",""weather_rain""]}]}";

        private const string CodesJson = @"{""codes_version"":1,""codes"":{""HOLO-RAIN"":""weather_rain"",""holo starter"":""bundle_starter""}}";

        private EntitlementService _entitlements;
        private PromoCodeRedeemer _redeemer;

        [SetUp]
        public void SetUp()
        {
            var catalog = JsonSkuCatalog.Parse(SkuCatalogJson, out var reason);
            Assert.IsNotNull(catalog, reason);
            _entitlements = new EntitlementService(Account, catalog, new InMemoryEntitlementStore());
            var codes = LocalPromoCodeSource.Parse(CodesJson, out var codeReason);
            Assert.IsNotNull(codes, codeReason);
            _redeemer = new PromoCodeRedeemer(_entitlements, codes, () => new DateTimeOffset(2026, 9, 15, 0, 0, 0, TimeSpan.Zero));
        }

        [TestCase("HOLO-RAIN")]
        [TestCase("holo-rain")]
        [TestCase("holo rain")]
        [TestCase("HOLORAIN")]
        [TestCase(" holo-RAIN ")]
        public void A_code_is_read_the_way_people_type_it(string typed)
        {
            var result = _redeemer.Redeem(typed);

            Assert.AreEqual(RedeemStatus.Redeemed, result.Status);
            Assert.AreEqual("weather_rain", result.Sku.Value);
            Assert.IsTrue(_entitlements.Owns(new Sku("weather_rain")));
        }

        [Test]
        public void Entering_the_same_code_again_changes_nothing()
        {
            Assert.AreEqual(RedeemStatus.Redeemed, _redeemer.Redeem("HOLO-RAIN").Status);
            Assert.AreEqual(RedeemStatus.AlreadyRedeemed, _redeemer.Redeem("holorain").Status);
        }

        [Test]
        public void A_code_can_grant_a_bundle_with_everything_in_it()
        {
            Assert.AreEqual(RedeemStatus.Redeemed, _redeemer.Redeem("HOLO-STARTER").Status);

            Assert.IsTrue(_entitlements.Owns(new Sku("char_paid")));
            Assert.IsTrue(_entitlements.Owns(new Sku("weather_rain")));
        }

        [TestCase("NOT-A-CODE", RedeemStatus.UnknownCode)]
        [TestCase("", RedeemStatus.MalformedCode)]
        [TestCase(null, RedeemStatus.MalformedCode)]
        [TestCase("---", RedeemStatus.MalformedCode)]
        [TestCase("holo/rain", RedeemStatus.MalformedCode)]
        public void Unusable_input_is_a_status_not_an_exception(string code, RedeemStatus expected)
        {
            Assert.AreEqual(expected, _redeemer.Redeem(code).Status);
        }

        [Test]
        public void A_redeemed_code_is_a_promo_channel_transaction()
        {
            _redeemer.Redeem("HOLO-RAIN");
            var store = new InMemoryEntitlementStore();
            var entitlements = new EntitlementService(Account, JsonSkuCatalog.Parse(SkuCatalogJson, out _), store);
            new PromoCodeRedeemer(entitlements, LocalPromoCodeSource.Parse(CodesJson, out _)).Redeem("HOLO-RAIN");

            var grant = store.Load(Account)[0];
            Assert.AreEqual(ChannelId.Promo.Value, grant.Channel.Value);
            Assert.AreEqual("HOLORAIN", grant.Transaction.Value, "the code is the transaction id");
        }

        [Test]
        public void Stub_code_file_in_the_project_loads()
        {
            var codes = LocalPromoCodeSource.Parse(File.ReadAllText("Assets/App/Commerce/Stub/promo_codes.json"), out var reason);

            Assert.IsNotNull(codes, reason);
            Assert.IsTrue(codes.TryResolve("HOLORAIN", out var sku));
            Assert.AreEqual("weather_rain", sku.Value);
        }

        [TestCase("{", "malformed:UnexpectedEnd")]
        [TestCase("[]", "not_object")]
        [TestCase(@"{""codes_version"":2,""codes"":{}}", "version_unsupported")]
        public void Unusable_code_file_returns_null_with_reason(string json, string expected)
        {
            Assert.IsNull(LocalPromoCodeSource.Parse(json, out var reason));
            Assert.AreEqual(expected, reason);
        }
    }
}
