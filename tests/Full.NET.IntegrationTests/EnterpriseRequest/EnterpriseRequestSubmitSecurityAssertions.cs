using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.EnterpriseRequest.Contracts;
using Full.NET.Modules.EnterpriseRequest.Generated;
using Full.NET.Modules.Organization.Contracts;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.IntegrationTests.EnterpriseRequest;

internal static partial class EnterpriseRequestAssertions
{
    public static async Task VerifySubmitRejectsUnprivilegedOrUnassignedActorAsync(
        FullNetApiFactory factory, bool submitGranted, CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken);
        using var client = factory.CreateClientForHost("localhost");
        var admin = await LoginAndEnterAcmeTenantAsync(client, cancellationToken);
        var unit = await CreateOrganizationUnitAsync(client, admin, cancellationToken);
        await EnterpriseRequestWorkflowBootstrap.PublishDemoApprovalDefinitionInTenantAsync(client, admin, cancellationToken);
        using var owner = factory.CreateClientForHost("localhost");
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        var available = await owner.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available", cancellationToken);
        Assert.IsNotNull(available);
        var acme = available.Single(value => value.Identifier == "acme");
        var permissions = new List<string> { EnterpriseRequestPermissions.Read, EnterpriseRequestPermissions.Update, EnterpriseRequestDetailPermissions.Read };
        if (submitGranted) permissions.Add(EnterpriseRequestWorkflowPermissions.Submit);
        var identity = await EnterpriseRequestAccessMatrixTests.PrepareMemberAsync(factory, owner, acme.Id, permissions);
        using var create = new HttpRequestMessage(HttpMethod.Post, BasePath)
        {
            Content = JsonContent.Create(new CreateEnterpriseRequestRequest($"SEC-{Guid.NewGuid():N}"[..16],
                "Submit authorization probe", EnterpriseRequestStatusKeys.Draft, 1m, identity.UserId))
        };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        create.Headers.Add(OrganizationRequestHeaders.OrganizationUnitId, unit.ToString("D"));
        using var createdResponse = await client.SendAsync(create, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, createdResponse.StatusCode, await createdResponse.Content.ReadAsStringAsync(cancellationToken));
        var created = await createdResponse.Content.ReadFromJsonAsync<EnterpriseRequestResponse>(cancellationToken);
        Assert.IsNotNull(created);

        var hostToken = await IntegrationTestAuthHelper.LoginAsHostUserAsync(client, identity.Username, cancellationToken: cancellationToken);
        var token = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(client, hostToken, acme.Id, cancellationToken);

        using var submit = new HttpRequestMessage(HttpMethod.Post, $"{BasePath}/{created.Id:D}/submit-for-approval");
        submit.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        // 请求头提供机构不能替代对记录原机构的写授权。
        submit.Headers.Add(OrganizationRequestHeaders.OrganizationUnitId, unit.ToString("D"));
        using var denied = await client.SendAsync(submit, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode, await denied.Content.ReadAsStringAsync(cancellationToken));
        using var problem = JsonDocument.Parse(await denied.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(submitGranted ? OrganizationErrorCodes.WriteAccessDenied : "authorization.permission_denied",
            problem.RootElement.GetProperty("code").GetString());
        using var writeAggregate = new HttpRequestMessage(HttpMethod.Put, $"{BasePath}/{created.Id:D}/aggregate")
        { Content = JsonContent.Create(new UpdateEnterpriseRequestAggregateRequest(
            new UpdateEnterpriseRequestRequest(created.RequestNumber, created.Title, created.Status, created.TotalAmount, created.ApplicantUserId, created.Version), [], [], [])) };
        writeAggregate.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        writeAggregate.Headers.Add(OrganizationRequestHeaders.OrganizationUnitId, unit.ToString("D"));
        using var aggregateDenied = await client.SendAsync(writeAggregate, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, aggregateDenied.StatusCode, await aggregateDenied.Content.ReadAsStringAsync(cancellationToken));
        using var read = new HttpRequestMessage(HttpMethod.Get, $"{BasePath}/{created.Id:D}");
        read.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        using var readResponse = await client.SendAsync(read, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, readResponse.StatusCode);
        var unchanged = await readResponse.Content.ReadFromJsonAsync<EnterpriseRequestResponse>(cancellationToken);
        Assert.IsNotNull(unchanged);
        Assert.AreEqual(created.Status, unchanged.Status);
        Assert.AreEqual(created.Version, unchanged.Version);
        Assert.AreEqual(created.UpdatedAtUtc, unchanged.UpdatedAtUtc);
    }
}
