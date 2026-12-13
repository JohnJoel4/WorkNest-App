using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Npgsql;
using WorkNest.Application.Billing;

namespace WorkNest.IntegrationTests;

public sealed class BillingTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;

    public BillingTests(TestApp app) => _app = app;

    private sealed record Ctx(ApiClient Owner, Guid Id)
    {
        public string Base => $"/api/v1/workspaces/{Id}";
        public string Billing => $"{Base}/billing";
    }

    private async Task<Ctx> NewWorkspaceAsync()
    {
        var owner = await _app.NewUserAsync();
        var id = (await owner.PostJsonAsync("/api/v1/workspaces", new { name = "Billing Co" })).GetProperty("id").GetGuid();
        return new Ctx(owner, id);
    }

    private static async Task JoinAsync(Ctx c, ApiClient user, string role)
    {
        await c.Owner.PostJsonAsync($"{c.Base}/invitations", new { email = user.Email, role });
        var link = await user.LastLinkAsync(user.Email, "invitations/accept");
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["token"];
        (await user.PostAsync("/api/v1/invitations/accept", new { token })).EnsureSuccessStatusCode();
    }

    // ---- signed webhook helpers -------------------------------------------------------------------------

    private static int _eventSeq;

    private static string SubscriptionEvent(string type, Guid workspace, string sub, string customer, string status, string price, long created, int quantity = 3, string? id = null, bool cancelAtEnd = false) =>
        JsonSerializer.Serialize(new
        {
            id = id ?? $"evt_{Interlocked.Increment(ref _eventSeq)}_{Guid.NewGuid():N}",
            type,
            created,
            data = new
            {
                @object = new
                {
                    id = sub,
                    customer,
                    status,
                    cancel_at_period_end = cancelAtEnd,
                    current_period_end = created + 2_592_000,
                    metadata = new { workspace_id = workspace },
                    items = new { data = new[] { new { quantity, price = new { id = price } } } },
                },
            },
        });

    private async Task<HttpResponseMessage> DeliverAsync(string payload, string? secret = TestApp.WebhookSecret, long? timestamp = null, bool omitSignature = false)
    {
        var ts = timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var http = _app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/stripe")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        if (!omitSignature && secret is not null)
        {
            request.Headers.Add("Stripe-Signature", $"t={ts},v1={StripeSignature.Sign(secret, ts, payload)}");
        }

        return await http.SendAsync(request);
    }

    private static async Task<string> OutcomeAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).GetProperty("outcome").GetString()!;
    }

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private async Task UpgradeAsync(Ctx c, string plan = "Pro", string sub = "sub_1", string customer = "cus_1", long? created = null)
    {
        var price = plan == "Pro" ? "price_pro" : "price_business";
        var outcome = await OutcomeAsync(await DeliverAsync(SubscriptionEvent("customer.subscription.created", c.Id, sub, customer, "active", price, created ?? Now())));
        Assert.Equal("applied", outcome);
    }

    // ---- status and authorization -------------------------------------------------------------------------

    [Fact]
    public async Task New_workspace_is_on_the_free_plan_with_usage_and_plan_catalog()
    {
        var c = await NewWorkspaceAsync();
        var status = await c.Owner.GetJsonAsync(c.Billing);
        Assert.Equal("Free", status.GetProperty("plan").GetString());
        Assert.Equal("None", status.GetProperty("status").GetString());
        Assert.Equal(1, status.GetProperty("usage").GetProperty("seats").GetInt32());
        Assert.Equal(5, status.GetProperty("limits").GetProperty("seats").GetInt32());
        var plans = status.GetProperty("plans").EnumerateArray().ToList();
        Assert.Equal(3, plans.Count);
        Assert.Equal(1200, plans[1].GetProperty("unitAmountCents").GetInt32());
        Assert.True(plans[1].GetProperty("purchasable").GetBoolean());
    }

    [Fact]
    public async Task Only_owner_can_start_checkout_or_open_the_portal_and_members_cannot_see_billing()
    {
        var c = await NewWorkspaceAsync();
        var admin = await _app.NewUserAsync();
        var member = await _app.NewUserAsync();
        await JoinAsync(c, admin, "Admin");
        await JoinAsync(c, member, "Member");

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(c.Billing)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync(c.Billing)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"{c.Billing}/checkout", new { plan = "Pro" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsync($"{c.Billing}/portal")).StatusCode);

        var outsider = await _app.NewUserAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(c.Billing)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PostAsync($"{c.Billing}/checkout", new { plan = "Pro" })).StatusCode);
    }

    [Fact]
    public async Task Checkout_returns_the_provider_url_and_sends_seats_workspace_and_email()
    {
        var c = await NewWorkspaceAsync();
        var result = await c.Owner.PostJsonAsync($"{c.Billing}/checkout", new { plan = "Business" });
        Assert.Equal("https://checkout.test/session/Business", result.GetProperty("url").GetString());
        var sent = _app.Billing.Checkouts.Last(r => r.WorkspaceId == c.Id);
        Assert.Equal(1, sent.Seats);
        Assert.Equal(c.Owner.Email, sent.CustomerEmail);
        Assert.EndsWith("?checkout=success", sent.SuccessUrl, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.Owner.PostAsync($"{c.Billing}/checkout", new { plan = "Free" })).StatusCode);
    }

    [Fact]
    public async Task Checkout_is_refused_when_already_subscribed_and_portal_needs_a_customer()
    {
        var c = await NewWorkspaceAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await c.Owner.PostAsync($"{c.Billing}/portal")).StatusCode);
        await UpgradeAsync(c);
        var again = await c.Owner.PostAsync($"{c.Billing}/checkout", new { plan = "Business" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var portal = await c.Owner.PostJsonAsync($"{c.Billing}/portal", null);
        Assert.Equal("https://portal.test/cus_1", portal.GetProperty("url").GetString());
    }

    [Fact]
    public async Task Billing_reports_503_when_the_gateway_is_not_configured()
    {
        var c = await NewWorkspaceAsync();
        _app.Billing.Configured = false;
        try
        {
            var response = await c.Owner.PostAsync($"{c.Billing}/checkout", new { plan = "Pro" });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("billing_not_configured", (await ApiClient.JsonAsync(response)).GetProperty("code").GetString());
            var status = await c.Owner.GetJsonAsync(c.Billing);
            Assert.False(status.GetProperty("stripeConfigured").GetBoolean());
        }
        finally
        {
            _app.Billing.Configured = true;
        }
    }

    // ---- webhook security -------------------------------------------------------------------------

    [Fact]
    public async Task Webhook_rejects_missing_wrong_stale_and_tampered_signatures()
    {
        var c = await NewWorkspaceAsync();
        var payload = SubscriptionEvent("customer.subscription.created", c.Id, "sub_sig", "cus_sig", "active", "price_pro", Now());

        Assert.Equal(HttpStatusCode.BadRequest, (await DeliverAsync(payload, omitSignature: true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DeliverAsync(payload, secret: "whsec_wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DeliverAsync(payload, timestamp: DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds())).StatusCode);

        // A valid signature over one payload does not authorize another.
        var ts = Now();
        using var http = _app.CreateClient();
        using var tampered = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/stripe") { Content = new StringContent(payload.Replace("price_pro", "price_business", StringComparison.Ordinal), Encoding.UTF8, "application/json") };
        tampered.Headers.Add("Stripe-Signature", $"t={ts},v1={StripeSignature.Sign(TestApp.WebhookSecret, ts, payload)}");
        Assert.Equal(HttpStatusCode.BadRequest, (await http.SendAsync(tampered)).StatusCode);

        // None of the rejected deliveries changed anything.
        Assert.Equal("Free", (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("plan").GetString());
    }

    [Fact]
    public async Task Webhook_needs_no_session_and_rejects_malformed_payloads()
    {
        var response = await DeliverAsync("not json");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DeliverAsync("{\"type\":\"x\"}")).StatusCode);
    }

    // ---- webhook behavior ---------------------------------------------------------------------------------

    [Fact]
    public async Task Subscription_events_upgrade_the_workspace_and_replays_are_idempotent()
    {
        var c = await NewWorkspaceAsync();
        var payload = SubscriptionEvent("customer.subscription.created", c.Id, "sub_idem", "cus_idem", "active", "price_pro", Now(), id: $"evt_idem_{c.Id:N}");
        Assert.Equal("applied", await OutcomeAsync(await DeliverAsync(payload)));
        Assert.Equal("duplicate", await OutcomeAsync(await DeliverAsync(payload)));

        var status = await c.Owner.GetJsonAsync(c.Billing);
        Assert.Equal("Pro", status.GetProperty("plan").GetString());
        Assert.Equal("Active", status.GetProperty("status").GetString());
        Assert.Equal(25, status.GetProperty("limits").GetProperty("seats").GetInt32());
        Assert.True(status.GetProperty("hasCustomer").GetBoolean());
    }

    [Fact]
    public async Task Concurrent_deliveries_of_the_same_event_apply_exactly_once()
    {
        var c = await NewWorkspaceAsync();
        var payload = SubscriptionEvent("customer.subscription.created", c.Id, "sub_race", "cus_race", "active", "price_pro", Now(), id: $"evt_race_{c.Id:N}");
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ => await OutcomeAsync(await DeliverAsync(payload))));
        Assert.Equal(1, outcomes.Count(o => o == "applied"));
        Assert.All(outcomes.Where(o => o != "applied"), o => Assert.Equal("duplicate", o));
        Assert.Equal("Pro", (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("plan").GetString());
    }

    [Fact]
    public async Task Out_of_order_events_do_not_overwrite_newer_state()
    {
        var c = await NewWorkspaceAsync();
        var t = Now();
        await UpgradeAsync(c, "Business", "sub_ooo", "cus_ooo", created: t);
        var stale = SubscriptionEvent("customer.subscription.updated", c.Id, "sub_ooo", "cus_ooo", "active", "price_pro", t - 100);
        Assert.Equal("ignored_stale", await OutcomeAsync(await DeliverAsync(stale)));
        Assert.Equal("Business", (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("plan").GetString());
    }

    [Fact]
    public async Task Payment_failure_keeps_paid_limits_and_deletion_returns_to_free()
    {
        var c = await NewWorkspaceAsync();
        var t = Now();
        await UpgradeAsync(c, "Pro", "sub_pf", "cus_pf", created: t);

        var failed = JsonSerializer.Serialize(new { id = $"evt_fail_{c.Id:N}", type = "invoice.payment_failed", created = t + 10, data = new { @object = new { subscription = "sub_pf", customer = "cus_pf" } } });
        Assert.Equal("applied", await OutcomeAsync(await DeliverAsync(failed)));
        var pastDue = await c.Owner.GetJsonAsync(c.Billing);
        Assert.Equal("PastDue", pastDue.GetProperty("status").GetString());
        Assert.Equal("Pro", pastDue.GetProperty("effectivePlan").GetString());

        var deleted = SubscriptionEvent("customer.subscription.deleted", c.Id, "sub_pf", "cus_pf", "canceled", "price_pro", t + 20);
        Assert.Equal("applied", await OutcomeAsync(await DeliverAsync(deleted)));
        var free = await c.Owner.GetJsonAsync(c.Billing);
        Assert.Equal("Canceled", free.GetProperty("status").GetString());
        Assert.Equal("Free", free.GetProperty("effectivePlan").GetString());
        Assert.Equal(5, free.GetProperty("limits").GetProperty("seats").GetInt32());

        // After cancelation a new subscription can be bought again.
        Assert.Equal(HttpStatusCode.OK, (await c.Owner.PostAsync($"{c.Billing}/checkout", new { plan = "Pro" })).StatusCode);
    }

    [Fact]
    public async Task Canceling_an_old_subscription_does_not_cancel_the_current_one()
    {
        var c = await NewWorkspaceAsync();
        var t = Now();
        await UpgradeAsync(c, "Pro", "sub_new", "cus_x", created: t);
        var oldDeleted = SubscriptionEvent("customer.subscription.deleted", c.Id, "sub_old", "cus_x", "canceled", "price_pro", t + 5);
        Assert.Equal("ignored_other_subscription", await OutcomeAsync(await DeliverAsync(oldDeleted)));
        Assert.Equal("Active", (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Events_for_unknown_workspaces_prices_and_types_are_acknowledged_without_effect()
    {
        var c = await NewWorkspaceAsync();
        var t = Now();
        Assert.Equal("ignored_unknown_workspace", await OutcomeAsync(await DeliverAsync(SubscriptionEvent("customer.subscription.created", Guid.NewGuid(), "sub_ghost", "cus_ghost", "active", "price_pro", t))));
        Assert.Equal("ignored_unknown_price", await OutcomeAsync(await DeliverAsync(SubscriptionEvent("customer.subscription.created", c.Id, "sub_p", "cus_p", "active", "price_unknown", t))));
        var other = JsonSerializer.Serialize(new { id = $"evt_other_{c.Id:N}", type = "charge.refunded", created = t, data = new { @object = new { id = "ch_1" } } });
        Assert.Equal("ignored_type", await OutcomeAsync(await DeliverAsync(other)));
        Assert.Equal("Free", (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("plan").GetString());
    }

    [Fact]
    public async Task Checkout_completed_links_the_customer_and_subscription_is_resolved_by_client_reference()
    {
        var c = await NewWorkspaceAsync();
        var t = Now();
        var completed = JsonSerializer.Serialize(new
        {
            id = $"evt_co_{c.Id:N}", type = "checkout.session.completed", created = t,
            data = new { @object = new { client_reference_id = c.Id, customer = "cus_co", subscription = "sub_co" } },
        });
        Assert.Equal("applied", await OutcomeAsync(await DeliverAsync(completed)));
        var mid = await c.Owner.GetJsonAsync(c.Billing);
        Assert.True(mid.GetProperty("hasCustomer").GetBoolean());
        Assert.Equal("Free", mid.GetProperty("effectivePlan").GetString()); // not paid until the subscription says so

        // The subscription event carries no workspace metadata here: it is found by subscription id.
        var sub = JsonSerializer.Serialize(new
        {
            id = $"evt_cs_{c.Id:N}", type = "customer.subscription.updated", created = t + 1,
            data = new { @object = new { id = "sub_co", customer = "cus_co", status = "active", items = new { data = new[] { new { quantity = 2, price = new { id = "price_business" } } } } } },
        });
        Assert.Equal("applied", await OutcomeAsync(await DeliverAsync(sub)));
        Assert.Equal("Business", (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("effectivePlan").GetString());
    }

    // ---- enforcement --------------------------------------------------------------------------------------

    [Fact]
    public async Task Free_plan_limits_active_projects_and_an_upgrade_or_archive_lifts_them()
    {
        var c = await NewWorkspaceAsync();
        string[] keys = ["AAA", "BBB", "CCC"];
        var ids = new List<Guid>();
        foreach (var key in keys)
        {
            ids.Add((await c.Owner.PostJsonAsync($"{c.Base}/projects", new { key, name = key })).GetProperty("id").GetGuid());
        }

        var blocked = await c.Owner.PostAsync($"{c.Base}/projects", new { key = "DDD", name = "Fourth" });
        Assert.Equal(HttpStatusCode.PaymentRequired, blocked.StatusCode);
        Assert.Equal("plan_limit_reached", (await ApiClient.JsonAsync(blocked)).GetProperty("code").GetString());

        await UpgradeAsync(c);
        Assert.Equal(HttpStatusCode.Created, (await c.Owner.PostAsync($"{c.Base}/projects", new { key = "DDD", name = "Fourth" })).StatusCode);
    }

    [Fact]
    public async Task Simultaneous_requests_cannot_exceed_a_limit()
    {
        var c = await NewWorkspaceAsync();
        var keys = new[] { "P1", "P2", "P3", "P4", "P5", "P6", "P7", "P8" };
        var codes = await Task.WhenAll(keys.Select(async k => (await c.Owner.PostAsync($"{c.Base}/projects", new { key = k, name = k })).StatusCode));
        Assert.Equal(3, codes.Count(x => x == HttpStatusCode.Created));
        Assert.Equal(5, codes.Count(x => x == HttpStatusCode.PaymentRequired));

        // Seats: the Free plan holds 5 including the owner, so 4 of 8 simultaneous invitations fit.
        var invites = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
            (await c.Owner.PostAsync($"{c.Base}/invitations", new { email = $"race{i}-{c.Id:N}@example.test", role = "Member" })).StatusCode));
        Assert.Equal(4, invites.Count(x => x == HttpStatusCode.Created));
        Assert.Equal(4, invites.Count(x => x == HttpStatusCode.PaymentRequired));

        var project = (await c.Owner.GetJsonAsync($"{c.Base}/projects")).EnumerateArray().First().GetProperty("id").GetGuid();
        var items = $"{c.Base}/projects/{project}/items";
        await c.Owner.PostJsonAsync(items, new { type = "Task", title = "seed", priority = "Medium" });
        await FillItemsAsync(c.Id, project, 495); // 496 of 500
        var created = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
            (await c.Owner.PostAsync(items, new { type = "Task", title = $"race {i}", priority = "Medium" })).StatusCode));
        Assert.Equal(4, created.Count(x => x == HttpStatusCode.Created));
        Assert.Equal(500, (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("usage").GetProperty("workItems").GetInt32());
    }

    [Fact]
    public async Task Archiving_a_project_frees_a_slot_on_the_free_plan()
    {
        var c = await NewWorkspaceAsync();
        var first = (await c.Owner.PostJsonAsync($"{c.Base}/projects", new { key = "ONE", name = "One" })).GetProperty("id").GetGuid();
        await c.Owner.PostJsonAsync($"{c.Base}/projects", new { key = "TWO", name = "Two" });
        await c.Owner.PostJsonAsync($"{c.Base}/projects", new { key = "THR", name = "Three" });
        Assert.Equal(HttpStatusCode.PaymentRequired, (await c.Owner.PostAsync($"{c.Base}/projects", new { key = "FOU", name = "Four" })).StatusCode);

        (await c.Owner.PutAsync($"{c.Base}/projects/{first}", new { name = "One", status = "Archived" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Created, (await c.Owner.PostAsync($"{c.Base}/projects", new { key = "FOU", name = "Four" })).StatusCode);
    }

    [Fact]
    public async Task Free_plan_limits_work_items_and_paid_plans_are_unlimited()
    {
        var c = await NewWorkspaceAsync();
        var project = (await c.Owner.PostJsonAsync($"{c.Base}/projects", new { key = "ITM", name = "Items" })).GetProperty("id").GetGuid();
        var items = $"{c.Base}/projects/{project}/items";
        await c.Owner.PostJsonAsync(items, new { type = "Task", title = "seed", priority = "Medium" });
        await FillItemsAsync(c.Id, project, 499);

        var blocked = await c.Owner.PostAsync(items, new { type = "Task", title = "one too many", priority = "Medium" });
        Assert.Equal(HttpStatusCode.PaymentRequired, blocked.StatusCode);
        Assert.Equal(500, (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("usage").GetProperty("workItems").GetInt32());

        await UpgradeAsync(c);
        Assert.Equal(HttpStatusCode.Created, (await c.Owner.PostAsync(items, new { type = "Task", title = "now fine", priority = "Medium" })).StatusCode);
    }

    private async Task FillItemsAsync(Guid workspace, Guid project, int count)
    {
        await using var conn = new NpgsqlConnection(_app.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO work_items (id, workspace_id, project_id, number, type, title, status, priority, reporter_id, created_at, updated_at)
            SELECT gen_random_uuid(), workspace_id, project_id, number + g, type, 'bulk ' || g, status, priority, reporter_id, now(), now()
            FROM work_items, generate_series(1, @n) g WHERE workspace_id = @w AND project_id = @p AND number = 1
            """, conn);
        cmd.Parameters.AddWithValue("n", count);
        cmd.Parameters.AddWithValue("w", workspace);
        cmd.Parameters.AddWithValue("p", project);
        Assert.Equal(count, await cmd.ExecuteNonQueryAsync());
        await using var bump = new NpgsqlCommand("UPDATE projects SET next_number = next_number + @n WHERE id = @p", conn);
        bump.Parameters.AddWithValue("n", count);
        bump.Parameters.AddWithValue("p", project);
        await bump.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Free_plan_limits_seats_including_pending_invitations_and_upgrade_lifts_it()
    {
        var c = await NewWorkspaceAsync();
        for (var i = 0; i < 4; i++)
        {
            await c.Owner.PostJsonAsync($"{c.Base}/invitations", new { email = $"seat{i}-{c.Id:N}@example.test", role = "Member" });
        }

        var blocked = await c.Owner.PostAsync($"{c.Base}/invitations", new { email = $"seat9-{c.Id:N}@example.test", role = "Member" });
        Assert.Equal(HttpStatusCode.PaymentRequired, blocked.StatusCode);
        Assert.Equal(5, (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("usage").GetProperty("seats").GetInt32());

        // Re-inviting an address that already holds a seat is not blocked.
        Assert.Equal(HttpStatusCode.Created, (await c.Owner.PostAsync($"{c.Base}/invitations", new { email = $"seat0-{c.Id:N}@example.test", role = "Member" })).StatusCode);

        await UpgradeAsync(c);
        Assert.Equal(HttpStatusCode.Created, (await c.Owner.PostAsync($"{c.Base}/invitations", new { email = $"seat9-{c.Id:N}@example.test", role = "Member" })).StatusCode);
    }

    [Fact]
    public async Task Accepting_an_invitation_after_a_downgrade_is_refused_when_over_the_limit()
    {
        var c = await NewWorkspaceAsync();
        await UpgradeAsync(c, sub: "sub_dg", customer: "cus_dg", created: Now() - 50);
        var people = new List<ApiClient>();
        for (var i = 0; i < 6; i++)
        {
            var u = await _app.NewUserAsync();
            await c.Owner.PostJsonAsync($"{c.Base}/invitations", new { email = u.Email, role = "Member" });
            people.Add(u);
        }

        // Five accept; the workspace then drops to Free (limit 5 seats) with one invitation still open.
        for (var i = 0; i < 4; i++)
        {
            var link = await people[i].LastLinkAsync(people[i].Email, "invitations/accept");
            var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Query)["token"];
            (await people[i].PostAsync("/api/v1/invitations/accept", new { token })).EnsureSuccessStatusCode();
        }

        var deleted = SubscriptionEvent("customer.subscription.deleted", c.Id, "sub_dg", "cus_dg", "canceled", "price_pro", Now());
        Assert.Equal("applied", await OutcomeAsync(await DeliverAsync(deleted)));
        // 5 members + 2 open invitations = 7 > 5: the next acceptance is refused with 402.
        var linkLast = await people[4].LastLinkAsync(people[4].Email, "invitations/accept");
        var tokenLast = System.Web.HttpUtility.ParseQueryString(new Uri(linkLast).Query)["token"];
        Assert.Equal(HttpStatusCode.PaymentRequired, (await people[4].PostAsync("/api/v1/invitations/accept", new { token = tokenLast })).StatusCode);
    }

    [Fact]
    public async Task Seat_changes_are_pushed_to_the_billing_provider_and_failures_never_block_members()
    {
        var c = await NewWorkspaceAsync();
        await UpgradeAsync(c, sub: "sub_seats", customer: "cus_seats");
        var member = await _app.NewUserAsync();
        await JoinAsync(c, member, "Member");
        Assert.Contains(_app.Billing.SeatUpdates, u => u.Subscription == "sub_seats" && u.Seats == 2);

        _app.Billing.FailSeatUpdates = true;
        try
        {
            var other = await _app.NewUserAsync();
            await JoinAsync(c, other, "Member"); // must still succeed
            var members = await c.Owner.GetJsonAsync($"{c.Base}/members");
            Assert.Equal(3, members.GetArrayLength());
        }
        finally
        {
            _app.Billing.FailSeatUpdates = false;
        }
    }

    [Fact]
    public async Task Billing_state_is_isolated_between_workspaces()
    {
        var a = await NewWorkspaceAsync();
        var b = await NewWorkspaceAsync();
        await UpgradeAsync(a, sub: "sub_iso_a", customer: "cus_iso_a");
        Assert.Equal("Pro", (await a.Owner.GetJsonAsync(a.Billing)).GetProperty("plan").GetString());
        Assert.Equal("Free", (await b.Owner.GetJsonAsync(b.Billing)).GetProperty("plan").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await b.Owner.GetAsync(a.Billing)).StatusCode);
    }

    [Fact]
    public void Live_keys_are_never_accepted()
    {
        Assert.False(WorkNest.Infrastructure.Billing.StripeGateway.IsTestKey("sk_live_abc"));
        Assert.False(WorkNest.Infrastructure.Billing.StripeGateway.IsTestKey("rk_live_abc"));
        Assert.False(WorkNest.Infrastructure.Billing.StripeGateway.IsTestKey(null));
        Assert.True(WorkNest.Infrastructure.Billing.StripeGateway.IsTestKey("sk_test_abc"));
    }

    // ---- development simulator ------------------------------------------------------------------------

    [Fact]
    public async Task Simulator_drives_the_real_pipeline_and_is_owner_only()
    {
        var c = await NewWorkspaceAsync();
        var admin = await _app.NewUserAsync();
        await JoinAsync(c, admin, "Admin");
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"{c.Billing}/simulate", new { plan = "Pro", status = "Active" })).StatusCode);

        await c.Owner.PostJsonAsync($"{c.Billing}/simulate", new { plan = "Business", status = "Active" });
        var status = await c.Owner.GetJsonAsync(c.Billing);
        Assert.Equal("Business", status.GetProperty("plan").GetString());

        await c.Owner.PostJsonAsync($"{c.Billing}/simulate", new { plan = "Business", status = "PastDue" });
        Assert.Equal("PastDue", (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("status").GetString());

        await c.Owner.PostJsonAsync($"{c.Billing}/simulate", new { plan = "Business", status = "Canceled" });
        Assert.Equal("Free", (await c.Owner.GetJsonAsync(c.Billing)).GetProperty("effectivePlan").GetString());
    }
}
