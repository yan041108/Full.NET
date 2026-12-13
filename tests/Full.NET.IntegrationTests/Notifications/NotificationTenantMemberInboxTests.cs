using System.Net;
using System.Net.Http.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.IntegrationTests.Notifications;

/// <summary>独立登录的普通成员接受邀请后，验证本人收件箱与发送、批量归档权限分离。</summary>
[TestClass]
public sealed class NotificationTenantMemberInboxTests
{
    private const string Inbox = "/api/v1/notifications/my-inbox-messages";
    private const string Send = "/api/v1/notifications/tenant-inbox-messages";

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Member_can_read_and_archive_personal_mail_without_send_or_batch_permissions(DatabaseProvider provider)
    {
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync();
        using var owner = factory.CreateClientForHost("localhost");
        var host = await IntegrationTestAuthHelper.LoginAsHostUserAsync(owner, "admin");
        owner.DefaultRequestHeaders.Authorization = new("Bearer", host);
        var tenants = await owner.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available");
        var tenantId = tenants!.Single(tenant => tenant.Identifier == "acme").Id;
        owner.DefaultRequestHeaders.Authorization = new("Bearer",
            await IntegrationTestTenantContextHelper.SwitchToTenantAsync(owner, host, tenantId));

        var username = $"recipient-{Guid.CreateVersion7():N}";
        var identity = await factory.CreateHostIdentityAsync(username,
            [InboxPermissions.Read, InboxPermissions.MarkRead, InboxPermissions.Archive,
                IdentityTenantMembershipPermissions.LeaveSelf, "tenancy.tenants.read", "tenancy.tenants.switch"],
            password: FullNetApiFactory.TestPassword);
        var email = username + "@example.com";
        await factory.EnsureHostUserProfileEmailAsync(identity.UserId, email, username);

        using var member = factory.CreateClientForHost("localhost");
        var token = await IntegrationTestAuthHelper.LoginAsHostUserAsync(member, username);
        member.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var message = new SendTenantInboxMessageRequest(identity.UserId, username, "归档后保留阅读时间");
        // 同一活动账号在入企前与退出后都不能成为收件人，也不暴露账号是否存在。
        await AssertRecipientUnavailableAsync(message);
        await AssertRecipientUnavailableAsync(message with { RecipientUserId = Guid.CreateVersion7() });
        Assert.AreEqual(0, await SentCountAsync());
        await IntegrationTestTenantContextHelper.InviteMemberAsync(owner, member, tenantId, identity.UserId, email);
        member.DefaultRequestHeaders.Authorization = new("Bearer",
            await IntegrationTestTenantContextHelper.SwitchToTenantAsync(member, token, tenantId));

        // 邀请也可能产生通知，只核对本次投递引起的未读数差值。
        var initial = await UnreadAsync();
        using var forbidden = await member.PostAsJsonAsync(Send, message);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var sent = await owner.PostAsJsonAsync(Send, message);
        Assert.AreEqual(HttpStatusCode.Created, sent.StatusCode);
        var delivered = await sent.Content.ReadFromJsonAsync<InboxMessageResponse>();
        Assert.IsNotNull(delivered);
        Assert.AreEqual(initial + 1, await UnreadAsync());
        Assert.AreEqual(message.Content, (await ItemsAsync(false)).Single(item => item.Id == delivered.Id).Content);

        using var read = await member.PostAsJsonAsync($"{Inbox}/{delivered.Id:D}/read", new { });
        Assert.AreEqual(HttpStatusCode.OK, read.StatusCode);
        var receipt = await read.Content.ReadFromJsonAsync<InboxMessageResponse>();
        Assert.IsNotNull(receipt);
        Assert.AreEqual(InboxMessageStatuses.Read, receipt.Status);
        Assert.IsNotNull(receipt.ReadAtUtc);
        Assert.AreEqual(initial, await UnreadAsync());
        using var batch = await member.PostAsJsonAsync($"{Inbox}/archive-batch", new ArchiveInboxMessagesRequest([delivered.Id]));
        Assert.AreEqual(HttpStatusCode.Forbidden, batch.StatusCode);
        using var archive = await member.PostAsJsonAsync($"{Inbox}/{delivered.Id:D}/archive", new { });
        Assert.AreEqual(HttpStatusCode.OK, archive.StatusCode);
        Assert.AreEqual(initial, (await archive.Content.ReadFromJsonAsync<InboxUnreadCountResponse>())!.UnreadCount);
        Assert.IsFalse((await ItemsAsync(false)).Any(item => item.Id == delivered.Id));
        var archived = (await ItemsAsync(true)).Single(item => item.Id == delivered.Id);
        Assert.IsNotNull(archived.ArchivedAtUtc);
        Assert.AreEqual(receipt.ReadAtUtc, archived.ReadAtUtc);
        Assert.AreEqual(initial, await UnreadAsync());

        var membership = await member.GetFromJsonAsync<TenantMemberResponse>("/api/v1/identity/tenant-members/me");
        Assert.IsNotNull(membership);
        using var left = await member.PostAsJsonAsync("/api/v1/identity/tenant-members/me/leave",
            new LeaveTenantMembershipRequest(membership.Version));
        Assert.AreEqual(HttpStatusCode.OK, left.StatusCode, await left.Content.ReadAsStringAsync());
        await AssertRecipientUnavailableAsync(message);
        Assert.AreEqual(1, await SentCountAsync());

        async Task AssertRecipientUnavailableAsync(SendTenantInboxMessageRequest body)
        {
            using var response = await owner.PostAsJsonAsync(Send, body);
            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode, await response.Content.ReadAsStringAsync());
            var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.AreEqual(NotificationsErrorCodes.InboxRecipientNotFound, problem.GetProperty("code").GetString());
        }

        async Task<int> SentCountAsync() =>
            (await owner.GetFromJsonAsync<System.Text.Json.JsonElement>($"{Inbox}/sent?title={username}")).GetProperty("total").GetInt32();

        async Task<int> UnreadAsync() =>
            (await member.GetFromJsonAsync<InboxUnreadCountResponse>($"{Inbox}/unread-count"))!.UnreadCount;

        async Task<InboxMessageResponse[]> ItemsAsync(bool archived) =>
            (await member.GetFromJsonAsync<InboxPage>($"{Inbox}?page=1&pageSize=100&archived={archived}"))!.Items;
    }

    private sealed record InboxPage(InboxMessageResponse[] Items);
}
