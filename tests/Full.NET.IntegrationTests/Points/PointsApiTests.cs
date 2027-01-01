using System.Net;
using System.Net.Http.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Growth.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Identity;

namespace Full.NET.IntegrationTests.Points;

/// <summary>以真实宿主验证积分路由、响应声明和匿名拒绝，不需要创建测试活动。</summary>
[TestClass]
public sealed class PointsApiTests
{
    [TestMethod]
    public async Task Points_operations_have_stable_contracts_and_reject_anonymous_requests()
    {
        await using var api = new FullNetApiFactory(DatabaseProvider.SqlServer, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync());
        await api.InitializeAsync();
        using var client = api.CreateClientForHost("localhost");
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var file = Path.Combine(FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "points-programs-v1.json");
        using var fixture = JsonDocument.Parse(await File.ReadAllTextAsync(file));
        var seen = new HashSet<string>();
        foreach (var path in fixture.RootElement.GetProperty("paths").EnumerateArray())
        {
            var url = path.GetProperty("path").GetString()!;
            foreach (var op in path.GetProperty("operations").EnumerateArray())
            {
                var method = new HttpMethod(op.GetProperty("method").GetString()!);
                var operationId = op.GetProperty("operationId").GetString()!;
                Assert.IsTrue(seen.Add(operationId));
                OpenApiPilotContractAssertions.AssertOperation(document.RootElement, url, method, operationId, "PointsPrograms",
                    op.GetProperty("successStatus").GetInt32(), "application/json",
                    op.TryGetProperty("requestSchema", out _) ? "application/json" : null);
                var id = Guid.CreateVersion7().ToString();
                using var request = new HttpRequestMessage(method, url.Replace("{program}", id, StringComparison.Ordinal)
                    .Replace("{id}", id, StringComparison.Ordinal).Replace("{user}", id, StringComparison.Ordinal));
                using var response = await client.SendAsync(request);
                Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, operationId);
            }
        }
        Assert.HasCount(17, seen);
        using var campaigns = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-campaigns-v1.json")));
        foreach (var path in campaigns.RootElement.GetProperty("paths").EnumerateArray())
        {
            var url = path.GetProperty("path").GetString()!;
            foreach (var op in path.GetProperty("operations").EnumerateArray())
            {
                var method = new HttpMethod(op.GetProperty("method").GetString()!);
                OpenApiPilotContractAssertions.AssertOperation(document.RootElement, url, method,
                    op.GetProperty("operationId").GetString()!, "GrowthCampaigns", 200, "application/json",
                    method == HttpMethod.Post ? "application/json" : null);
                using var request = new HttpRequestMessage(method, url.Replace("{id}", Guid.CreateVersion7().ToString(), StringComparison.Ordinal));
                using var response = await client.SendAsync(request);
                Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
        using var promoters = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-promoters-v1.json")));
        foreach (var path in promoters.RootElement.GetProperty("paths").EnumerateArray())
        {
            var url = path.GetProperty("path").GetString()!;
            foreach (var op in path.GetProperty("operations").EnumerateArray())
            {
                var method = new HttpMethod(op.GetProperty("method").GetString()!);
                OpenApiPilotContractAssertions.AssertOperation(document.RootElement, url, method,
                    op.GetProperty("operationId").GetString()!, "GrowthPromoters", 200, "application/json",
                    method == HttpMethod.Post ? "application/json" : null);
                using var request = new HttpRequestMessage(method, url.Replace("{id}", Guid.CreateVersion7().ToString(), StringComparison.Ordinal));
                using var response = await client.SendAsync(request);
                Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
        using var referrals = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-referral-links-v1.json")));
        using var attribution = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-referral-attribution-v1.json")));
        using var budgets = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-referral-budgets-v1.json")));
        using var channels = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-referral-channels-v1.json")));
        using var observations = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-referral-observations-v1.json")));
        using var cases = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-referral-cases-v1.json")));
        using var appealFunds = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "points-referral-appeal-funds-v1.json")));
        using var liveFeed = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "tenancy-product-referral-feed-v1.json")));
        foreach (var (snapshot, tag) in new[] { (referrals, "GrowthReferralLinks"), (attribution, "GrowthReferralAttribution"),
            (budgets, "GrowthReferralBudgets"), (channels, "GrowthReferralChannels"), (observations, "GrowthReferralObservations"),
            (cases, "GrowthReferralCases"), (appealFunds, "PointsReferralAppeals"), (liveFeed, "ProductReferralFeed") })
        foreach (var path in snapshot.RootElement.GetProperty("paths").EnumerateArray())
        {
            var url = path.GetProperty("path").GetString()!;
            foreach (var op in path.GetProperty("operations").EnumerateArray())
            {
                var method = new HttpMethod(op.GetProperty("method").GetString()!);
                var id = Guid.CreateVersion7().ToString();
                using var request = new HttpRequestMessage(method, url.Replace("{id}", id, StringComparison.Ordinal)
                    .Replace("{programId}", id, StringComparison.Ordinal).Replace("{campaignId}", id, StringComparison.Ordinal)
                    .Replace("{productCode}", "education", StringComparison.Ordinal));
                if (op.TryGetProperty("anonymous", out var publicAccess) && publicAccess.GetBoolean())
                {
                    // 公开预览自己的错误契约不含认证挑战。受保护端点继续使用通用断言。
                    var preview = document.RootElement.GetProperty("paths").GetProperty(url).GetProperty("post");
                    Assert.AreEqual(op.GetProperty("operationId").GetString(), preview.GetProperty("operationId").GetString());
                    Assert.AreEqual(tag, preview.GetProperty("tags")[0].GetString());
                    Assert.AreEqual(0, preview.GetProperty("security").GetArrayLength());
                    Assert.IsTrue(preview.GetProperty("requestBody").GetProperty("content").TryGetProperty("application/json", out _));
                    var previewResponses = preview.GetProperty("responses");
                    Assert.IsTrue(previewResponses.GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _));
                    foreach (var status in new[] { "400", "404", "429" })
                        Assert.IsTrue(previewResponses.GetProperty(status).GetProperty("content").TryGetProperty("application/problem+json", out _));
                    request.Content = JsonContent.Create(new { productCode = "education", code = new string('a', 32) });
                    using var missing = await client.SendAsync(request);
                    Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
                    Assert.IsTrue(missing.Headers.CacheControl?.NoStore == true);
                    continue;
                }
                OpenApiPilotContractAssertions.AssertOperation(document.RootElement, url, method,
                    op.GetProperty("operationId").GetString()!, tag, 200, "application/json",
                    op.TryGetProperty("requestSchema", out _) ? "application/json" : null,
                    requiresSignature: op.TryGetProperty("authentication", out var authentication) && authentication.GetString() == "Signature");
                using var response = await client.SendAsync(request);
                Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
        using var mergeCases = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-merge-cases-v1.json")));
        foreach (var path in mergeCases.RootElement.GetProperty("paths").EnumerateArray())
        {
            var url = path.GetProperty("path").GetString()!;
            foreach (var op in path.GetProperty("operations").EnumerateArray())
            {
                var method = new HttpMethod(op.GetProperty("method").GetString()!);
                OpenApiPilotContractAssertions.AssertOperation(document.RootElement, url, method,
                    op.GetProperty("operationId").GetString()!, "GrowthMergeCases", 200, "application/json",
                    method == HttpMethod.Post ? "application/json" : null);
                using var request = new HttpRequestMessage(method, url.Replace("{id}", Guid.CreateVersion7().ToString(), StringComparison.Ordinal));
                using var response = await client.SendAsync(request);
                Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
        using var historyContract = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(
            FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "growth-history-v1.json")));
        foreach (var route in historyContract.RootElement.GetProperty("paths").EnumerateArray())
        {
            var url = route.GetProperty("path").GetString()!;
            OpenApiPilotContractAssertions.AssertOperation(document.RootElement, url, HttpMethod.Get,
                route.GetProperty("operations")[0].GetProperty("operationId").GetString()!, "GrowthHistory", 200, "application/json", null);
            using var anonymousHistory = await client.GetAsync(url);
            Assert.AreEqual(HttpStatusCode.Unauthorized, anonymousHistory.StatusCode);
        }
        const string activation = "/api/v1/growth/me/activation";
        OpenApiPilotContractAssertions.AssertOperation(document.RootElement, activation, HttpMethod.Get,
            "growthGetMyActivation", "GrowthActivation", 200, "application/json", null);
        using var anonymous = await client.GetAsync(activation);
        Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        const string checkins = "/api/v1/growth/me/checkins";
        foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post })
        {
            var write = method == HttpMethod.Post;
            OpenApiPilotContractAssertions.AssertOperation(document.RootElement, checkins, method,
                write ? "growthCreateCheckin" : "growthListMyCheckins", "GrowthCheckins", 200,
                "application/json", write ? "application/json" : null);
            using var response = await client.SendAsync(new HttpRequestMessage(method, checkins));
            Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            var taskUrl = "/api/v1/growth/me/tasks" + (write ? "/login" : "");
            OpenApiPilotContractAssertions.AssertOperation(document.RootElement, taskUrl, method,
                write ? "growthConfirmMyLogin" : "growthListMyTasks", "GrowthDailyTasks", 200,
                "application/json", write ? "application/json" : null);
            using var denied = await client.SendAsync(new HttpRequestMessage(method, taskUrl));
            Assert.AreEqual(HttpStatusCode.Unauthorized, denied.StatusCode);
        }
        await IdentitySignatureAuthenticationAssertions.VerifyProductReferralIntakeAsync(api, client);
    }

    /// <summary>用独立的运营、复核和参与者会话贯穿真实鉴权、产品准入与账本，撤权后旧令牌不能继续使用。</summary>
    [TestMethod]
    public async Task Tenant_members_can_issue_review_and_read_only_their_own_product_wallet()
    {
        await using var api = new FullNetApiFactory(DatabaseProvider.SqlServer, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync());
        await api.InitializeAsync();
        using var host = api.CreateClientForHost("localhost");
        using var author = api.CreateClientForHost("acme.localhost");
        using var reviewer = api.CreateClientForHost("acme.localhost");
        using var owner = api.CreateClientForHost("acme.localhost");
        var tenant = await IntegrationTestTenantContextHelper.GetCurrentTenantAsync(author);
        var config = api.Services.GetRequiredService<IConfiguration>().GetSection("FullNet:Tenancy:Products:0");
        config["TenantId"] = tenant.Id.ToString();
        config["Host"] = "acme.localhost";
        config["Code"] = "alpha";
        config["ClientId"] = "fullnet-admin";
        config["Version"] = "1";
        config["Enabled"] = "true";

        var participant = $"points-{Guid.CreateVersion7():N}";
        async Task<Guid> SignInAsync(HttpClient client, int index, params string[] rights)
        {
            var identity = await api.CreateHostIdentityAsync(index == 2 ? participant : $"points-{Guid.CreateVersion7():N}",
                [.. rights, "tenancy.tenants.switch"], password: FullNetApiFactory.TestPassword);
            config[$"Users:{index}"] = identity.UserId.ToString();
            await using var scope = api.Services.CreateAsyncScope();
            var current = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
            current.SetTenant(new TenantContext(tenant.Id, "acme", "Acme Corporation"));
            try
            {
                var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
                Assert.AreEqual(1, await command.ExecuteAsync(TenantMembershipSql.InsertMember,
                    IdentitySqlParameters.Create(("Id", Guid.CreateVersion7()), ("UserId", identity.UserId),
                        ("MemberRole", TenantMemberRoles.Member), ("Status", TenantMemberStatuses.Active),
                        ("CreatedAtUtc", DateTimeOffset.UtcNow), ("UpdatedAtUtc", DateTimeOffset.UtcNow), ("Version", 1))));
            }
            finally { current.Clear(); }
            var token = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(host, identity.AccessToken, tenant.Id);
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
            return identity.UserId;
        }

        static async Task<Guid> PostAsync(HttpClient client, string path, object input)
        {
            using var response = await client.PostAsJsonAsync(path, input);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        await SignInAsync(author, 0, "points.programs.create", "points.grants.create", "points.wallets.read",
            "growth.merge_cases.read", "growth.rewards.read", "growth.campaigns.read", "growth.campaigns.create", "growth.campaigns.simulate", "growth.campaigns.review");
        await SignInAsync(reviewer, 1, "points.budgets.approve", "points.grants.approve", "growth.campaigns.review", "growth.campaigns.stop",
            "points.programs.read", "points.programs.pause", "points.programs.clear", "points.programs.archive", "growth.merge_cases.read", "growth.merge_cases.review", "growth.rewards.recover", "growth.tasks.read");
        var userId = await SignInAsync(owner, 2, "tenancy.tenants.read", "points.wallets.read", "growth.checkins.read", "growth.checkins.create",
            "growth.tasks.read", "growth.tasks.confirm_login", "growth.tasks.enter_product", "growth.activation.read");
        const string cases = "/api/v1/growth/merge-cases";
        using var deniedCases = await owner.GetAsync(cases + "?status=Open");
        Assert.AreEqual(HttpStatusCode.Forbidden, deniedCases.StatusCode);
        var casePage = await author.GetFromJsonAsync<JsonElement>(cases + "?status=Open");
        Assert.AreEqual(0, casePage.GetProperty("items").GetArrayLength());
        using var invalidCases = await author.GetAsync(cases + "?status=Other");
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidCases.StatusCode);
        var reviewUrl = cases + "/" + Guid.CreateVersion7() + "/reviews";
        using var deniedReview = await author.PostAsJsonAsync(reviewUrl, new { action = "Retain" });
        Assert.AreEqual(HttpStatusCode.Forbidden, deniedReview.StatusCode);
        using var missingCase = await reviewer.PostAsJsonAsync(reviewUrl, new { action = "Retain" });
        Assert.AreEqual(HttpStatusCode.Conflict, missingCase.StatusCode);
        const string programs = "/api/v1/points/programs";
        const string wallet = "/api/v1/points/me/accounts";
        using var forbidden = await owner.GetAsync(programs);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var program = await PostAsync(author, programs, new { requestId = Guid.CreateVersion7(), budgetLimit = "90", validDays = 30 });
        await PostAsync(reviewer, $"{programs}/{program}/activations", new { version = 1 });
        const string checkins = "/api/v1/growth/me/checkins";
        using var unconfigured = await owner.GetAsync(checkins);
        Assert.AreEqual(HttpStatusCode.Forbidden, unconfigured.StatusCode);
        var policy = api.Services.GetRequiredService<IConfiguration>().GetSection("FullNet:Growth:Checkins:0");
        policy["TenantId"] = tenant.Id.ToString();
        policy["ProductCode"] = "alpha";
        policy["ProgramId"] = program.ToString();
        policy["TimeZoneId"] = "Asia/Shanghai";
        policy["Enabled"] = "true";
        using var unauthorized = await author.GetAsync(checkins);
        Assert.AreEqual(HttpStatusCode.Forbidden, unauthorized.StatusCode);
        var calendar = await owner.GetFromJsonAsync<JsonElement>(checkins);
        Assert.IsTrue(calendar.GetProperty("canCheckin").GetBoolean());
        var day = calendar.GetProperty("today").GetInt32();
        var key = calendar.GetProperty("requestId").GetGuid();
        using var forged = await owner.PostAsJsonAsync(checkins, new { programId = Guid.CreateVersion7(), activityDate = day, requestId = key });
        Assert.AreEqual(HttpStatusCode.Conflict, forged.StatusCode);
        var checkinId = await PostAsync(owner, checkins, new { programId = program, activityDate = day, requestId = key });
        Assert.AreEqual(checkinId, await PostAsync(owner, checkins, new { programId = program, activityDate = day, requestId = Guid.CreateVersion7() }));
        var recorded = await owner.GetFromJsonAsync<JsonElement>(checkins);
        Assert.AreEqual("Submitted", recorded.GetProperty("days")[0].GetProperty("status").GetString());
        Assert.IsFalse(recorded.GetProperty("canCheckin").GetBoolean());
        const string tasks = "/api/v1/growth/me/tasks";
        var rule = api.Services.GetRequiredService<IConfiguration>().GetSection("FullNet:Growth:Tasks:0");
        foreach (var property in new[] { "TenantId", "ProductCode", "TimeZoneId", "ProgramId", "Enabled" })
            rule[property] = policy[property];
        rule["AdmissionVersion"] = "1";
        rule["Version"] = "3";
        rule["LoginClientId"] = "fullnet-admin";
        rule["AllowedRegions"] = "CN-SH,CN-BJ";
        var district = api.Services.GetRequiredService<IConfiguration>().GetSection("FullNet:Tenancy:ProductRegions:0");
        district["TenantId"] = tenant.Id.ToString();
        district["UserId"] = userId.ToString();
        district["ProductCode"] = "alpha";
        district["AdmissionVersion"] = "1";
        district["FromUtc"] = "2020-01-01T00:00:00Z";
        district["UntilUtc"] = "2100-01-01T00:00:00Z";
        district["RegionCode"] = "CN-BJ";
        district["Verified"] = "true";
        rule["FromUtc"] = "2020-01-01T00:00:00Z";
        rule["UntilUtc"] = "2100-01-01T00:00:00Z";
        const string activation = "/api/v1/growth/me/activation";
        using var disabled = await owner.GetAsync(activation);
        Assert.AreEqual(HttpStatusCode.Forbidden, disabled.StatusCode);
        var firstRule = api.Services.GetRequiredService<IConfiguration>().GetSection("FullNet:Growth:ActivationRewards:0");
        foreach (var field in new[] { "TenantId", "ProductCode", "TimeZoneId", "ProgramId", "Enabled", "AdmissionVersion",
            "Version", "FromUtc", "UntilUtc" })
            firstRule[field] = rule[field];
        using var noPermission = await author.GetAsync(activation);
        Assert.AreEqual(HttpStatusCode.Forbidden, noPermission.StatusCode);
        var firstStatus = await owner.GetFromJsonAsync<JsonElement>(activation + "?userId=" + Guid.CreateVersion7());
        Assert.AreEqual("Unconfirmed", firstStatus.GetProperty("status").GetString());
        Assert.IsFalse(firstStatus.TryGetProperty("participantId", out _));
        var settings = api.Services.GetRequiredService<IConfiguration>();
        var fact = settings.GetSection("FullNet:Tenancy:ProductActivations:0");
        var person = settings.GetSection("FullNet:Identity:ProductParticipants:0");
        var participantId = Guid.CreateVersion7();
        foreach (var item in new[] { fact, person })
        {
            item["TenantId"] = tenant.Id.ToString();
            item["ProductCode"] = "alpha";
            item["UserId"] = userId.ToString();
            item["ParticipantId"] = participantId.ToString();
        }
        fact["FirstActivation"] = "true";
        fact["AdmissionVersion"] = "1";
        fact["Id"] = Guid.CreateVersion7().ToString();
        fact["OccurredAtUtc"] = "2020-02-01T00:00:00Z";
        person["State"] = "MergePending";
        person["ValidUntilUtc"] = "2100-01-01T00:00:00Z";
        using (var worker = new ActivationWorker(api.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ActivationWorker>.Instance))
        {
            await worker.RunOnceAsync(CancellationToken.None);
            Assert.AreEqual("ReviewRequired", (await owner.GetFromJsonAsync<JsonElement>(activation)).GetProperty("status").GetString());
            person["State"] = "Verified";
            Assert.AreEqual("Processing", (await owner.GetFromJsonAsync<JsonElement>(activation)).GetProperty("status").GetString());
            await worker.RunOnceAsync(CancellationToken.None);
            await worker.RunOnceAsync(CancellationToken.None);
            var accepted = await owner.GetFromJsonAsync<JsonElement>(activation);
            Assert.AreEqual("Submitted", accepted.GetProperty("status").GetString());
            Assert.AreEqual("50", accepted.GetProperty("amount").GetString());
            Assert.AreEqual(20200201, accepted.GetProperty("activityDate").GetInt32());
            Assert.IsFalse(accepted.TryGetProperty("sourceId", out _));
        }
        const string rewards = "/api/v1/growth/rewards";
        var filter = $"?programId={program:D}&kind=Activation";
        using var deniedQueue = await owner.GetAsync(rewards + filter + "&status=Submitted");
        Assert.AreEqual(HttpStatusCode.Forbidden, deniedQueue.StatusCode);
        var submissions = await author.GetFromJsonAsync<JsonElement>(rewards + filter + "&status=Submitted");
        var entry = submissions.GetProperty("items").EnumerateArray().Single();
        var inspectPath = rewards + "/" + entry.GetProperty("id").GetGuid();
        var detail = await author.GetFromJsonAsync<JsonElement>(inspectPath + filter);
        Assert.AreEqual("Waiting", detail.GetProperty("decision").GetString());
        Assert.IsFalse(entry.TryGetProperty("userId", out _));
        using var deniedRecovery = await author.PostAsJsonAsync(inspectPath + "/recoveries",
            new { programId = program, kind = "Activation", expectedStatus = "Submitted", attemptNo = 0, action = "Retry" });
        Assert.AreEqual(HttpStatusCode.Forbidden, deniedRecovery.StatusCode);
        const string campaigns = "/api/v1/growth/campaigns";
        using var forbiddenDraft = await owner.GetAsync(campaigns);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbiddenDraft.StatusCode);
        var requestKey = Guid.CreateVersion7();
        var draft = new { requestId = requestKey, programId = program, sourceVersion = 3,
            startsAtUtc = "2020-01-01T00:00:00Z", endsAtUtc = "2100-01-01T00:00:00Z",
            loginAmount = "4", workflowAmount = "0", budgetLimit = "25", regionCode = "CN-SH", stackingMode = "Independent" };
        using var invalidMode = await author.PostAsJsonAsync(campaigns, draft with { stackingMode = "Exclusive" });
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidMode.StatusCode);
        using var invalidRegion = await author.PostAsJsonAsync(campaigns, draft with { regionCode = "CN-GD" });
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidRegion.StatusCode);
        using var invalidBudget = await author.PostAsJsonAsync(campaigns, draft with { budgetLimit = "025" });
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidBudget.StatusCode);
        var campaign = await PostAsync(author, campaigns, draft);
        using var changedBudget = await author.PostAsJsonAsync(campaigns, draft with { budgetLimit = "26" });
        Assert.AreEqual(HttpStatusCode.Conflict, changedBudget.StatusCode);
        Assert.AreEqual(campaign, await PostAsync(author, campaigns, draft));
        var command = new { programId = program, versionNo = 1 };
        var approve = new { programId = program, versionNo = 1, approve = true };
        var path = campaigns + "/" + campaign;
        using var forbiddenBudget = await owner.GetAsync(path + "/budget");
        Assert.AreEqual(HttpStatusCode.Forbidden, forbiddenBudget.StatusCode);
        var preview = await author.GetFromJsonAsync<JsonElement>(path + "/budget");
        Assert.AreEqual("25", preview.GetProperty("remaining").GetString());
        Assert.AreEqual("0", preview.GetProperty("reserved").GetString());
        using var early = await reviewer.PostAsJsonAsync(path + "/reviews", approve);
        Assert.AreEqual(HttpStatusCode.Conflict, early.StatusCode);
        await PostAsync(author, path + "/simulations", command);
        using var own = await author.PostAsJsonAsync(path + "/reviews", approve);
        Assert.AreEqual(HttpStatusCode.Forbidden, own.StatusCode);
        await PostAsync(reviewer, path + "/reviews", approve);
        var published = await author.GetFromJsonAsync<JsonElement>(campaigns);
        Assert.AreEqual("Active", published.GetProperty("items")[0].GetProperty("status").GetString());
        Assert.AreEqual("CN-SH", published.GetProperty("items")[0].GetProperty("regionCode").GetString());
        Assert.AreEqual(2, published.GetProperty("sources")[0].GetProperty("allowedRegions").GetArrayLength());
        var excluded = await owner.GetFromJsonAsync<JsonElement>(tasks + "?regionCode=CN-SH");
        Assert.AreEqual(0, excluded.GetProperty("ruleVersion").GetInt32());
        Assert.IsFalse(excluded.TryGetProperty("regionCode", out _));
        district["RegionCode"] = "CN-SH";
        var confirmation = new { programId = program, ruleVersion = 1, activityDate = day };
        Assert.IsFalse((await owner.GetFromJsonAsync<JsonElement>(tasks)).GetProperty("canConfirm").GetBoolean());
        using var noEntryRight = await author.PostAsync(tasks + "/login-entry", null);
        Assert.AreEqual(HttpStatusCode.Forbidden, noEntryRight.StatusCode);
        using var simulatedEntry = await owner.PostAsync(tasks + "/login-entry", null);
        Assert.AreEqual(HttpStatusCode.OK, simulatedEntry.StatusCode);
        Assert.IsFalse((await simulatedEntry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recorded").GetBoolean());
        using var simulated = await owner.PostAsJsonAsync(tasks + "/login", confirmation);
        Assert.AreEqual(HttpStatusCode.Conflict, simulated.StatusCode);
        using var wrongRole = await author.GetAsync(tasks);
        Assert.AreEqual(HttpStatusCode.Forbidden, wrongRole.StatusCode);

        // 模拟身份及租户切换均不能产生凭证。只有经密码认证并进入目标产品后才可确认。
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { username = participant, password = FullNetApiFactory.TestPassword })
        };
        login.Headers.Add("Origin", "http://localhost");
        using var result = await host.SendAsync(login);
        Assert.AreEqual(HttpStatusCode.OK, result.StatusCode, await result.Content.ReadAsStringAsync());
        var accessToken = (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
        // 移动端始终访问同一受信 Host，不把令牌转发到租户列表提供的域名。
        using var mobile = api.CreateClientForHost("localhost");
        mobile.DefaultRequestHeaders.Authorization = new("Bearer", accessToken);
        var beforeSwitch = await mobile.GetFromJsonAsync<JsonElement>("/api/v1/me");
        Assert.AreEqual("host", beforeSwitch.GetProperty("scope").GetString());
        Assert.AreEqual("host", beforeSwitch.GetProperty("actorScope").GetString());
        Assert.AreEqual(userId, beforeSwitch.GetProperty("id").GetGuid());
        var platformRights = beforeSwitch.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()).ToHashSet();
        Assert.IsTrue(platformRights.Contains("tenancy.tenants.read") && platformRights.Contains("tenancy.tenants.switch"));
        Assert.AreEqual(JsonValueKind.Null, beforeSwitch.GetProperty("tenantId").ValueKind);
        var available = await mobile.GetFromJsonAsync<JsonElement>("/api/v1/tenancy/available");
        var choice = available.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == tenant.Id);
        using var change = await mobile.PutAsJsonAsync("/api/v1/tenancy/context", new { tenantId = tenant.Id });
        Assert.AreEqual(HttpStatusCode.OK, change.StatusCode);
        var switched = await change.Content.ReadFromJsonAsync<JsonElement>();
        var selectedContext = switched.GetProperty("context");
        Assert.AreEqual(tenant.Id, selectedContext.GetProperty("tenantId").GetGuid());
        mobile.DefaultRequestHeaders.Authorization = new("Bearer", switched.GetProperty("accessToken").GetString());
        var afterSwitch = await mobile.GetFromJsonAsync<JsonElement>("/api/v1/me");
        Assert.AreEqual(userId, afterSwitch.GetProperty("id").GetGuid());
        Assert.AreEqual(tenant.Id, afterSwitch.GetProperty("tenantId").GetGuid());
        Assert.AreEqual(selectedContext.GetProperty("scope").GetString(), afterSwitch.GetProperty("scope").GetString());
        Assert.AreEqual(beforeSwitch.GetProperty("sessionId").GetGuid(), afterSwitch.GetProperty("sessionId").GetGuid());
        Assert.AreEqual("host", afterSwitch.GetProperty("actorScope").GetString());
        Assert.AreEqual(choice.GetProperty("identifier").GetString(), selectedContext.GetProperty("identifier").GetString());
        var tenantRights = afterSwitch.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()).ToHashSet();
        Assert.IsTrue(tenantRights.Contains("points.wallets.read") && tenantRights.Contains("growth.tasks.enter_product"));
        owner.DefaultRequestHeaders.Authorization = mobile.DefaultRequestHeaders.Authorization;
        Assert.IsTrue((await owner.GetFromJsonAsync<JsonElement>(tasks)).GetProperty("canConfirm").GetBoolean());
        using var stale = await owner.PostAsJsonAsync(tasks + "/login", new { programId = program, ruleVersion = 2, activityDate = day });
        Assert.AreEqual(HttpStatusCode.Conflict, stale.StatusCode);
        using var wrongProductHost = await mobile.PostAsync(tasks + "/login-entry", null);
        Assert.AreEqual(HttpStatusCode.Forbidden, wrongProductHost.StatusCode);
        config["Host"] = "localhost";
        var mobileWallet = await mobile.GetFromJsonAsync<JsonElement>(wallet);
        Assert.AreEqual(program, mobileWallet.GetProperty("programId").GetGuid());
        Assert.IsFalse((await mobile.GetFromJsonAsync<JsonElement>(tasks)).GetProperty("loginQueued").GetBoolean());
        using var entered = await mobile.PostAsync(tasks + "/login-entry", null);
        config["Host"] = "acme.localhost";
        Assert.AreEqual(HttpStatusCode.OK, entered.StatusCode);
        Assert.IsTrue((await entered.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recorded").GetBoolean());
        var queued = await owner.GetFromJsonAsync<JsonElement>(tasks);
        Assert.IsTrue(queued.GetProperty("loginQueued").GetBoolean());
        Assert.IsFalse(queued.GetProperty("canConfirm").GetBoolean());
        var loginId = await PostAsync(owner, tasks + "/login", confirmation);
        Assert.AreEqual(loginId, await PostAsync(owner, tasks + "/login", confirmation));
        var confirmed = await owner.GetFromJsonAsync<JsonElement>(tasks);
        Assert.IsFalse(confirmed.GetProperty("canConfirm").GetBoolean());
        Assert.AreEqual(1, confirmed.GetProperty("days").GetArrayLength());
        Assert.AreEqual("4", confirmed.GetProperty("days")[0].GetProperty("amount").GetString());
        await PostAsync(reviewer, path + "/stops", command);
        var stoppedCalendar = await owner.GetFromJsonAsync<JsonElement>(tasks);
        Assert.IsFalse(stoppedCalendar.GetProperty("loginEnabled").GetBoolean());
        Assert.AreEqual(1, stoppedCalendar.GetProperty("days").GetArrayLength());
        Assert.IsFalse(confirmed.GetProperty("days")[0].TryGetProperty("sourceId", out _));
        var requestId = Guid.CreateVersion7();
        var grant = await PostAsync(author, $"{programs}/{program}/grants", new { requestId, userId, amount = "30", reason = "产品试点" });
        var pending = await owner.GetFromJsonAsync<JsonElement>(wallet);
        Assert.AreEqual("30", pending.GetProperty("pending").GetString());
        await PostAsync(reviewer, $"{programs}/{program}/grants/{grant}/reviews", new { requestId, userId, amount = "30", approve = true });
        var mine = await owner.GetFromJsonAsync<JsonElement>(wallet);
        Assert.AreEqual("30", mine.GetProperty("available").GetString());
        Assert.AreEqual("0", mine.GetProperty("frozen").GetString());
        Assert.AreEqual("0", mine.GetProperty("debt").GetString());
        var other = await author.GetFromJsonAsync<JsonElement>($"{wallet}?userId={userId}");
        Assert.AreEqual("0", other.GetProperty("available").GetString());
        // 在隔离库将原批次推进到到期点。禁用期间的扫描不得改变旧账。
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var current = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
            current.SetTenant(new TenantContext(tenant.Id, "acme", "Acme Corporation"));
            try
            {
                var statement = new SqlStatement("test.points.due", """
                    UPDATE fn_points_batch SET ExpiresAtUtc = @Due
                    WHERE TenantId = @TenantId AND ProductCode = @Product AND ProgramId = @Program AND UserId = @User
                    """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
                var args = new Dictionary<string, object?>
                {
                    ["Due"] = DateTimeOffset.UtcNow.AddDays(-1), ["Product"] = "alpha", ["Program"] = program, ["User"] = userId
                };
                Assert.AreEqual(1, await scope.ServiceProvider.GetRequiredService<ICommandExecutor>().ExecuteAsync(statement, args));
            }
            finally { current.Clear(); }
        }
        async Task ScanAsync()
        {
            using var worker = new PointsExpiryWorker(api.Services.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<PointsExpiryWorker>.Instance);
            await worker.RunOnceAsync(CancellationToken.None);
        }
        config["Enabled"] = "false";
        await ScanAsync();
        using var revoked = await owner.GetAsync(wallet);
        Assert.AreEqual(HttpStatusCode.Forbidden, revoked.StatusCode);
        config["Version"] = "2";
        config["Enabled"] = "true";
        var entries = $"/api/v1/points/me/entries?program={program}";
        Assert.AreEqual(2, (await owner.GetFromJsonAsync<JsonElement>(entries)).GetArrayLength());
        await ScanAsync();
        await ScanAsync();
        var activity = await owner.GetFromJsonAsync<JsonElement>(entries);
        Assert.AreEqual(3, activity.GetArrayLength());
        Assert.AreEqual("Expire", activity[2].GetProperty("entryKind").GetString());
        Assert.AreEqual("0", activity[2].GetProperty("frozenDelta").GetString());
        Assert.AreEqual("0", activity[2].GetProperty("debtDelta").GetString());
        Assert.AreEqual("30", activity[2].GetProperty("expiredAmount").GetString());

        // 清算后没有当前计划，仍能凭原计划核查，具备处置权限也不能重投。
        var plans = await reviewer.GetFromJsonAsync<JsonElement>(programs);
        var currentVersion = plans.EnumerateArray().Single().GetProperty("version").GetInt32();
        await PostAsync(reviewer, $"{programs}/{program}/pauses", new { version = currentVersion });
        using var blockedClearing = await reviewer.PostAsJsonAsync($"{programs}/{program}/clearings", new { version = currentVersion + 1 });
        Assert.AreEqual(HttpStatusCode.Conflict, blockedClearing.StatusCode);
        Assert.AreEqual("points.growth.unsettled", (await blockedClearing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        // API 宿主没有独立 Worker，按真实增长原件调用积分受理，再用授权处置接口同步原单。
        await using (var settlement = api.Services.CreateAsyncScope())
        {
            var services = settlement.ServiceProvider;
            var current = services.GetRequiredService<CurrentTenantAccessor>();
            current.SetTenant(new TenantContext(tenant.Id, "acme", "Acme Corporation"));
            try
            {
                foreach (var (kind, id) in new[] { ("Activation", entry.GetProperty("id").GetGuid()), ("Login", loginId), ("Checkin", checkinId) })
                {
                    var row = await services.GetRequiredService<RewardSource>().FindAsync(kind, "alpha", id, CancellationToken.None);
                    var verified = await services.GetRequiredService<RewardSource>().VerifyAsync(row!.Original, CancellationToken.None);
                    Assert.IsNotNull(verified);
                    var accepted = await services.GetRequiredService<PointsService>().AcceptGrowthAsync(verified, static () => false, CancellationToken.None);
                    Assert.IsTrue(accepted.IsSuccess);
                    using var sync = await reviewer.PostAsJsonAsync($"{rewards}/{id}/recoveries", new
                    {
                        programId = program, kind, expectedStatus = "Submitted", expectedPointsStatus = "Unavailable", attemptNo = 0, action = "Sync"
                    });
                    Assert.AreEqual(HttpStatusCode.OK, sync.StatusCode, await sync.Content.ReadAsStringAsync());
                }
            }
            finally { current.Clear(); }
        }
        await PostAsync(reviewer, $"{programs}/{program}/clearings", new { version = currentVersion + 1 });
        var oldPage = await author.GetFromJsonAsync<JsonElement>(rewards + filter + "&status=Unavailable");
        Assert.IsTrue(oldPage.GetProperty("historical").GetBoolean());
        Assert.AreEqual(entry.GetProperty("id").GetGuid(), oldPage.GetProperty("items")[0].GetProperty("id").GetGuid());
        await PostAsync(reviewer, $"{programs}/{program}/archives", new { version = currentVersion + 2 });
        var historical = await author.GetFromJsonAsync<JsonElement>(inspectPath + filter);
        Assert.IsTrue(historical.GetProperty("historical").GetBoolean());
        Assert.AreEqual("Aligned", historical.GetProperty("decision").GetString());
        Assert.AreEqual(1, historical.GetProperty("history").GetArrayLength());
        using var invalidCursor = await author.GetAsync(inspectPath + filter + "&beforeAttempt=0");
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidCursor.StatusCode);
        using var historicalWrite = await reviewer.PostAsJsonAsync(inspectPath + "/recoveries",
            new { programId = program, kind = "Activation", expectedStatus = "Submitted", attemptNo = 0, action = "Retry" });
        Assert.AreEqual(HttpStatusCode.Conflict, historicalWrite.StatusCode);
        // 产品已无当前计划，仍按原账号读取，禁止从参数或运营权限扩大范围。
        const string historyRoot = "/api/v1/growth/me/history/";
        foreach (var slug in new[] { "checkins", "logins", "workflows", "learning", "activation" })
        {
            using var notMine = await author.GetAsync(historyRoot + slug);
            Assert.AreEqual(HttpStatusCode.Forbidden, notMine.StatusCode);
            var minePage = await owner.GetFromJsonAsync<JsonElement>(historyRoot + slug + "?userId=" + Guid.CreateVersion7());
            var items = minePage.GetProperty("items");
            Assert.AreEqual(slug is "workflows" or "learning" ? 0 : 1, items.GetArrayLength());
            if (items.GetArrayLength() == 0) continue;
            Assert.AreEqual(program, items[0].GetProperty("programId").GetGuid());
            Assert.AreEqual("Unavailable", items[0].GetProperty("status").GetString());
            foreach (var sensitive in new[] { "userId", "sourceId", "participantId", "operatorId", "grantId", "tenantId" })
                Assert.IsFalse(items[0].TryGetProperty(sensitive, out _));
        }
        var scopedHistory = await reviewer.GetFromJsonAsync<JsonElement>(historyRoot + "logins?userId=" + userId);
        Assert.AreEqual(0, scopedHistory.GetProperty("items").GetArrayLength());
        using var noActivation = await reviewer.GetAsync(historyRoot + "activation");
        Assert.AreEqual(HttpStatusCode.Forbidden, noActivation.StatusCode);
        foreach (var bad in new[] { "wrong", $"20260230.{program:N}", $"20261230.{Guid.Empty:N}" })
        {
            using var invalidHistory = await owner.GetAsync(historyRoot + "checkins?before=" + bad);
            Assert.AreEqual(HttpStatusCode.BadRequest, invalidHistory.StatusCode);
        }
        config["Enabled"] = "false";
        using var revokedHistory = await owner.GetAsync(historyRoot + "logins");
        Assert.AreEqual(HttpStatusCode.Forbidden, revokedHistory.StatusCode);
        using var unauthorizedRead = await reviewer.GetAsync(inspectPath + filter);
        Assert.AreEqual(HttpStatusCode.Forbidden, unauthorizedRead.StatusCode);
    }
}
