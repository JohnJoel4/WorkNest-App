using WorkNest.Application.Billing;
using WorkNest.Application.Common;
using WorkNest.Domain.Billing;

namespace WorkNest.UnitTests;

public sealed class BillingRulesTests
{
    [Theory]
    [InlineData(Plan.Pro, SubscriptionStatus.Active, Plan.Pro)]
    [InlineData(Plan.Pro, SubscriptionStatus.Trialing, Plan.Pro)]
    [InlineData(Plan.Business, SubscriptionStatus.PastDue, Plan.Business)]
    [InlineData(Plan.Pro, SubscriptionStatus.Canceled, Plan.Free)]
    [InlineData(Plan.Pro, SubscriptionStatus.Incomplete, Plan.Free)]
    [InlineData(Plan.Business, SubscriptionStatus.None, Plan.Free)]
    public void Effective_plan_follows_subscription_status(Plan plan, SubscriptionStatus status, Plan expected) =>
        Assert.Equal(expected, PlanCatalog.Effective(plan, status));

    [Fact]
    public void Plans_grow_monotonically_and_business_is_unlimited()
    {
        var free = PlanCatalog.LimitsFor(Plan.Free);
        var pro = PlanCatalog.LimitsFor(Plan.Pro);
        Assert.True(pro.Seats > free.Seats && pro.Projects > free.Projects);
        Assert.Null(pro.WorkItems);
        Assert.Equal(new PlanLimits(null, null, null), PlanCatalog.LimitsFor(Plan.Business));
    }

    private const string Secret = "whsec_unit";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    private static string Header(string payload, long ts, string secret = Secret) => $"t={ts},v1={StripeSignature.Sign(secret, ts, payload)}";

    [Fact]
    public void Valid_signature_is_accepted() =>
        StripeSignature.Verify(Header("{}", Now.ToUnixTimeSeconds()), "{}", Secret, Now);

    [Fact]
    public void Any_of_several_v1_signatures_may_match()
    {
        var ts = Now.ToUnixTimeSeconds();
        StripeSignature.Verify($"t={ts},v1=deadbeef,v1={StripeSignature.Sign(Secret, ts, "{}")}", "{}", Secret, Now);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("t=abc,v1=00")]
    public void Malformed_headers_are_rejected(string header) =>
        Assert.Equal(400, Assert.Throws<AppException>(() => StripeSignature.Verify(header, "{}", Secret, Now)).StatusCode);

    [Fact]
    public void Wrong_secret_tampered_payload_and_old_timestamp_are_rejected()
    {
        var ts = Now.ToUnixTimeSeconds();
        Assert.Equal(400, Assert.Throws<AppException>(() => StripeSignature.Verify(Header("{}", ts, "other"), "{}", Secret, Now)).StatusCode);
        Assert.Equal(400, Assert.Throws<AppException>(() => StripeSignature.Verify(Header("{}", ts), "{ }", Secret, Now)).StatusCode);
        var old = Now.AddMinutes(-6).ToUnixTimeSeconds();
        Assert.Equal(400, Assert.Throws<AppException>(() => StripeSignature.Verify(Header("{}", old), "{}", Secret, Now)).StatusCode);
        var future = Now.AddMinutes(6).ToUnixTimeSeconds();
        Assert.Equal(400, Assert.Throws<AppException>(() => StripeSignature.Verify(Header("{}", future), "{}", Secret, Now)).StatusCode);
    }

    [Fact]
    public void Missing_secret_means_webhooks_are_not_configured() =>
        Assert.Equal(503, Assert.Throws<AppException>(() => StripeSignature.Verify(Header("{}", Now.ToUnixTimeSeconds()), "{}", null, Now)).StatusCode);
}
