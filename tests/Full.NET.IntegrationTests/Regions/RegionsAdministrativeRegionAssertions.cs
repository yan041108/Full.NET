using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Regions.Contracts;
using Full.NET.Seeding.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Regions;

/// <summary>行政区域纵向切片验收夹具。</summary>
internal static class RegionsAdministrativeRegionAssertions
{
    public static async Task VerifyAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default,
        bool useSchemaTemplate = true)
    {
        await factory.InitializeAsync(cancellationToken, useSchemaTemplate);
        using var client = factory.CreateClientForHost("localhost");
        await OpenApiRegionsAdministrativeRegionsContractAssertions.VerifyAsync(client, cancellationToken);

        var adminToken = await LoginAsHostAdminAsync(client, cancellationToken);
        var baselineCount = await CountRegionsAsync(client, adminToken, cancellationToken);
        Assert.IsTrue(baselineCount >= 14, "Baseline seed should provide at least 14 regions.");

        var roots = await ListChildrenAsync(client, adminToken, null, cancellationToken);
        Assert.IsTrue(roots.Any(item => item.Code == "110000"));
        Assert.IsTrue(roots.Any(item => item.Code == "440000"));

        var tree = await GetTreeAsync(client, adminToken, null, 3, cancellationToken);
        Assert.IsTrue(tree.Any(node => node.Code == "110000" && node.Children.Count > 0));

        var created = await CreateRegionAsync(
            client,
            adminToken,
            new CreateAdministrativeRegionRequest(
                null,
                "999999",
                "测试省",
                "测试",
                "中国,测试省",
                null,
                null,
                1,
                "省",
                "ceshi",
                null,
                null,
                99,
                "integration"),
            cancellationToken);
        Assert.AreEqual("999999", created.Code);
        Assert.AreEqual(1, created.Version);

        var fetched = await GetRegionAsync(client, adminToken, created.Id, cancellationToken);
        Assert.AreEqual("测试省", fetched.Name);

        var updated = await UpdateRegionAsync(
            client,
            adminToken,
            created.Id,
            new UpdateAdministrativeRegionRequest(
                null,
                "测试省更新",
                "测试",
                "中国,测试省",
                null,
                null,
                1,
                "省",
                "ceshi",
                null,
                null,
                99,
                "integration-updated",
                created.Version),
            cancellationToken);
        Assert.AreEqual("测试省更新", updated.Name);
        Assert.AreEqual(2, updated.Version);

        var dataset = new ImportAdministrativeRegionsRequest(
            "china.administrative",
            "1.0.1",
            "digest-apply",
            AdministrativeRegionImportMergeModes.Merge,
            [
                new ImportAdministrativeRegionItem(
                    "999999",
                    null,
                    "测试省更新",
                    "测试",
                    "中国,测试省",
                    null,
                    null,
                    1,
                    "省",
                    "ceshi",
                    null,
                    null,
                    99),
                new ImportAdministrativeRegionItem(
                    "999998",
                    "999999",
                    "测试市",
                    "测试市",
                    "中国,测试省,测试市",
                    null,
                    null,
                    2,
                    null,
                    null,
                    null,
                    null,
                    10),
            ]);
        var importPreview = await PreviewImportAsync(client, adminToken, dataset, cancellationToken);
        Assert.HasCount(1, importPreview.Added);
        Assert.AreEqual("999998", importPreview.Added[0].Code);
        Assert.AreEqual(64, importPreview.PreviewToken.Length);
        var importApplied = await ApplyImportAsync(client, adminToken,
            new(dataset, importPreview.PreviewToken), cancellationToken);
        Assert.AreEqual(1, importApplied.AddedCount);
        Assert.AreEqual(importPreview.Updated.Count, importApplied.UpdatedCount);
        Assert.AreEqual("1.0.1", importApplied.Manifest.DatasetVersion);

        var manifest = await GetLatestManifestAsync(client, adminToken, cancellationToken);
        Assert.AreEqual("digest-apply", manifest.SourceDigest);
        await VerifyImportBoundariesAsync(client, adminToken, created.Id, cancellationToken);

        await VerifySeedIdempotencyAsync(factory, cancellationToken);

        var deleteTarget = await GetRegionAsync(client, adminToken, created.Id, cancellationToken);
        var beforeDelete = await CountRegionsAsync(client, adminToken, cancellationToken);
        using var staleRequest = CreateBearerJsonRequest(
            HttpMethod.Post,
            $"/api/v1/regions/administrative-regions/{created.Id:D}/delete",
            adminToken,
            new DeleteAdministrativeRegionRequest(deleteTarget.Version - 1));
        using var staleResponse = await client.SendAsync(staleRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Conflict, staleResponse.StatusCode);
        Assert.AreEqual(beforeDelete, await CountRegionsAsync(client, adminToken, cancellationToken));
        Assert.IsTrue((await ListChildrenAsync(client, adminToken, created.Id, cancellationToken))
            .Any(child => child.Code == "999998"));
        using var deleteRequest = CreateBearerJsonRequest(
            HttpMethod.Post,
            $"/api/v1/regions/administrative-regions/{created.Id:D}/delete",
            adminToken,
            new DeleteAdministrativeRegionRequest(deleteTarget.Version));
        using var deleteResponse = await client.SendAsync(deleteRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.AreEqual(beforeDelete - 2, await CountRegionsAsync(client, adminToken, cancellationToken));
        Assert.IsFalse((await ListChildrenAsync(client, adminToken, null, cancellationToken))
            .Any(root => root.Id == created.Id));

        // 将已审核的父子节点一起移除，删除结果不能取决于数据库内部处理记录的顺序。
        var keep = new ImportAdministrativeRegionItem("999997", null, "预览后新增", null, null, null,
            null, 1, null, null, null, null, 0);
        var replacement = new ImportAdministrativeRegionsRequest(
            "china.administrative", "1.0.4", "digest-replace", AdministrativeRegionImportMergeModes.Replace, [keep]);
        var reviewedReplacement = await PreviewImportAsync(client, adminToken, replacement, cancellationToken);
        Assert.IsGreaterThan(1, reviewedReplacement.Removed.Count);
        var replaced = await ApplyImportAsync(client, adminToken,
            new(replacement, reviewedReplacement.PreviewToken), cancellationToken);
        Assert.AreEqual(reviewedReplacement.Removed.Count, replaced.RemovedCount);
        Assert.AreEqual(1L, await CountRegionsAsync(client, adminToken, cancellationToken));
        Assert.AreEqual(keep.Code, (await ListChildrenAsync(client, adminToken, null, cancellationToken)).Single().Code);
    }

    private static async Task VerifySeedIdempotencyAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var currentTenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        currentTenant.SetHost();
        try
        {
            var orchestrator = scope.ServiceProvider.GetRequiredService<ISeedOrchestrator>();
            var first = await orchestrator.RunAsync(SeedProfile.Baseline, cancellationToken);
            var second = await orchestrator.RunAsync(SeedProfile.Baseline, cancellationToken);
            Assert.IsTrue(first.IsSuccess);
            Assert.IsTrue(second.IsSuccess);
            Assert.IsTrue(second.Value!.SkippedCount >= first.Value!.SkippedCount);
        }
        finally
        {
            currentTenant.Clear();
        }
    }

    /// <summary>无变化的导入不改行版本；危险替换和跨既有父链的循环在预览、应用时都须拒绝。</summary>
    private static async Task VerifyImportBoundariesAsync(
        HttpClient client,
        string token,
        Guid rootId,
        CancellationToken cancellationToken)
    {
        var root = await GetRegionAsync(client, token, rootId, cancellationToken);
        var unchanged = new ImportAdministrativeRegionItem(
            "999999", null, "测试省更新", "测试", "中国,测试省", null, null, 1, "省", "ceshi", null, null, 99);
        var merge = new ImportAdministrativeRegionsRequest(
            "china.administrative", "1.0.2", "digest-unchanged", AdministrativeRegionImportMergeModes.Merge, [unchanged]);
        var preview = await PreviewImportAsync(client, token, merge, cancellationToken);
        var application = new ImportAdministrativeRegionsApplyRequest(merge, preview.PreviewToken);
        await AssertImportErrorAsync(client, token, "apply", application with { PreviewToken = "" },
            HttpStatusCode.BadRequest, RegionsErrorCodes.ImportInvalid, cancellationToken);
        await AssertImportErrorAsync(client, token, "apply", application with
        {
            Dataset = merge with { Items = [unchanged with { Name = "未经预览" }] }
        }, HttpStatusCode.Conflict, RegionsErrorCodes.ConcurrencyConflict, cancellationToken);
        await AssertImportErrorAsync(client, token, "apply", application with
        {
            Dataset = merge with { MergeMode = AdministrativeRegionImportMergeModes.Replace }
        }, HttpStatusCode.Conflict, RegionsErrorCodes.ConcurrencyConflict, cancellationToken);
        var applied = await ApplyImportAsync(client, token, application, cancellationToken);
        await AssertImportErrorAsync(client, token, "apply", application,
            HttpStatusCode.Conflict, RegionsErrorCodes.ConcurrencyConflict, cancellationToken);
        await AssertImportErrorAsync(client, token, "preview", merge,
            HttpStatusCode.Conflict, RegionsErrorCodes.DatasetVersionExists, cancellationToken);
        Assert.AreEqual(0, applied.UpdatedCount);
        Assert.AreEqual(root, await GetRegionAsync(client, token, rootId, cancellationToken));

        var before = await CountRegionsAsync(client, token, cancellationToken);
        var replace = merge with { MergeMode = AdministrativeRegionImportMergeModes.Replace, DatasetVersion = "1.0.3" };
        var child = unchanged with { Code = "999998", ParentCode = "999999", Level = 2 };
        var rejected = new (ImportAdministrativeRegionsRequest Body, string Code)[]
        {
            (replace with { Items = [unchanged, child with { Name = "" }] }, RegionsErrorCodes.ImportInvalid),
            (replace with { Items = [unchanged, unchanged] }, RegionsErrorCodes.ImportInvalid),
            (replace with { Items = [child] }, RegionsErrorCodes.ImportParentUnresolved),
            (merge with { DatasetVersion = replace.DatasetVersion, Items = [unchanged with { ParentCode = child.Code }] }, RegionsErrorCodes.ImportInvalid),
            (merge with { DatasetVersion = replace.DatasetVersion, Items = [unchanged with { Level = 0 }] }, RegionsErrorCodes.ImportInvalid)
        };
        foreach (var (body, code) in rejected)
        {
            await AssertImportErrorAsync(client, token, "preview", body, HttpStatusCode.BadRequest, code, cancellationToken);
            await AssertImportErrorAsync(client, token, "apply", new ImportAdministrativeRegionsApplyRequest(body, ""),
                HttpStatusCode.BadRequest, RegionsErrorCodes.ImportInvalid, cancellationToken);
        }

        Assert.AreEqual(before, await CountRegionsAsync(client, token, cancellationToken));
        Assert.AreEqual(root, await GetRegionAsync(client, token, rootId, cancellationToken));
        var latest = await GetLatestManifestAsync(client, token, cancellationToken);
        Assert.AreEqual(applied.Manifest.Id, latest.Id);

        // 替换预览后编辑既有节点，旧令牌不得覆盖人工修改或删除未提交的其他节点。
        var reviewed = await PreviewImportAsync(client, token, replace, cancellationToken);
        Assert.IsNotEmpty(reviewed.Removed);
        var edited = await UpdateRegionAsync(client, token, rootId,
            new UpdateAdministrativeRegionRequest(null, "并发修改", "测试", "中国,测试省", null, null, 1, "省",
                "ceshi", null, null, 99, null, root.Version), cancellationToken);
        await AssertImportErrorAsync(client, token, "apply", new ImportAdministrativeRegionsApplyRequest(replace, reviewed.PreviewToken),
            HttpStatusCode.Conflict, RegionsErrorCodes.ConcurrencyConflict, cancellationToken);
        Assert.AreEqual(before, await CountRegionsAsync(client, token, cancellationToken));
        Assert.AreEqual(edited, await GetRegionAsync(client, token, rootId, cancellationToken));
        Assert.AreEqual(latest.Id, (await GetLatestManifestAsync(client, token, cancellationToken)).Id);

        var beforeInsert = await PreviewImportAsync(client, token, replace, cancellationToken);
        var addedAfterPreview = await CreateRegionAsync(client, token,
            new CreateAdministrativeRegionRequest(null, "999997", "预览后新增", null, null, null, null,
                1, null, null, null, null, 0, null), cancellationToken);
        await AssertImportErrorAsync(client, token, "apply",
            new ImportAdministrativeRegionsApplyRequest(replace, beforeInsert.PreviewToken),
            HttpStatusCode.Conflict, RegionsErrorCodes.ConcurrencyConflict, cancellationToken);
        Assert.AreEqual(addedAfterPreview, await GetRegionAsync(client, token, addedAfterPreview.Id, cancellationToken));
        Assert.AreEqual(latest.Id, (await GetLatestManifestAsync(client, token, cancellationToken)).Id);

        // 同一个新预览并发提交两次，只允许一个请求写入，另一个必须得到可识别的冲突。
        var retry = merge with { DatasetVersion = "1.0.3" };
        var refreshed = await PreviewImportAsync(client, token, retry, cancellationToken);
        Assert.HasCount(1, refreshed.Updated);
        var confirmed = new ImportAdministrativeRegionsApplyRequest(retry, refreshed.PreviewToken);
        async Task<HttpStatusCode> SubmitAsync()
        {
            using var request = CreateBearerJsonRequest(HttpMethod.Post,
                "/api/v1/regions/administrative-regions/import/apply", token, confirmed);
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(cancellationToken);
                Assert.AreEqual(RegionsErrorCodes.ConcurrencyConflict, problem.GetProperty("code").GetString());
            }

            return response.StatusCode;
        }

        var statuses = await Task.WhenAll(SubmitAsync(), SubmitAsync());
        CollectionAssert.AreEquivalent(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, statuses);
        Assert.AreEqual(edited.Version + 1, (await GetRegionAsync(client, token, rootId, cancellationToken)).Version);
        Assert.AreEqual(retry.DatasetVersion, (await GetLatestManifestAsync(client, token, cancellationToken)).DatasetVersion);
    }

    private static async Task AssertImportErrorAsync<T>(
        HttpClient client, string token, string action, T body, HttpStatusCode expected, string code,
        CancellationToken cancellationToken)
    {
        using var request = CreateBearerJsonRequest(HttpMethod.Post,
            $"/api/v1/regions/administrative-regions/import/{action}", token, body);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(expected, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(cancellationToken);
        Assert.AreEqual(code, problem.GetProperty("code").GetString());
    }

    private static async Task<long> CountRegionsAsync(
        HttpClient client,
        string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/regions/administrative-regions?page=1&pageSize=1");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<PagedResult<AdministrativeRegionResponse>>(
            cancellationToken);
        return page!.Total;
    }

    private static async Task<IReadOnlyList<AdministrativeRegionChildResponse>> ListChildrenAsync(
        HttpClient client,
        string accessToken,
        Guid? parentId,
        CancellationToken cancellationToken)
    {
        var path = parentId is null
            ? "/api/v1/regions/administrative-regions/children"
            : $"/api/v1/regions/administrative-regions/children?parentId={parentId:D}";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IReadOnlyList<AdministrativeRegionChildResponse>>(
            cancellationToken))!;
    }

    private static async Task<IReadOnlyList<AdministrativeRegionTreeNodeResponse>> GetTreeAsync(
        HttpClient client,
        string accessToken,
        Guid? parentId,
        int maxDepth,
        CancellationToken cancellationToken)
    {
        var path = parentId is null
            ? $"/api/v1/regions/administrative-regions/tree?maxDepth={maxDepth}"
            : $"/api/v1/regions/administrative-regions/tree?parentId={parentId:D}&maxDepth={maxDepth}";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IReadOnlyList<AdministrativeRegionTreeNodeResponse>>(
            cancellationToken))!;
    }

    private static async Task<AdministrativeRegionResponse> CreateRegionAsync(
        HttpClient client,
        string accessToken,
        CreateAdministrativeRegionRequest body,
        CancellationToken cancellationToken)
    {
        using var request = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/regions/administrative-regions",
            accessToken,
            body);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdministrativeRegionResponse>(cancellationToken))!;
    }

    private static async Task<AdministrativeRegionResponse> GetRegionAsync(
        HttpClient client,
        string accessToken,
        Guid regionId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/regions/administrative-regions/{regionId:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdministrativeRegionResponse>(cancellationToken))!;
    }

    private static async Task<AdministrativeRegionResponse> UpdateRegionAsync(
        HttpClient client,
        string accessToken,
        Guid regionId,
        UpdateAdministrativeRegionRequest body,
        CancellationToken cancellationToken)
    {
        using var request = CreateBearerJsonRequest(
            HttpMethod.Put,
            $"/api/v1/regions/administrative-regions/{regionId:D}",
            accessToken,
            body);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdministrativeRegionResponse>(cancellationToken))!;
    }

    private static async Task<ImportAdministrativeRegionsPreviewResponse> PreviewImportAsync(
        HttpClient client,
        string accessToken,
        ImportAdministrativeRegionsRequest body,
        CancellationToken cancellationToken)
    {
        using var request = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/regions/administrative-regions/import/preview",
            accessToken,
            body);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportAdministrativeRegionsPreviewResponse>(
            cancellationToken))!;
    }

    private static async Task<ImportAdministrativeRegionsApplyResponse> ApplyImportAsync(
        HttpClient client,
        string accessToken,
        ImportAdministrativeRegionsApplyRequest body,
        CancellationToken cancellationToken)
    {
        using var request = CreateBearerJsonRequest(
            HttpMethod.Post,
            "/api/v1/regions/administrative-regions/import/apply",
            accessToken,
            body);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportAdministrativeRegionsApplyResponse>(
            cancellationToken))!;
    }

    private static async Task<AdministrativeRegionDatasetManifestResponse> GetLatestManifestAsync(
        HttpClient client,
        string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/regions/administrative-regions/dataset-manifest/latest?datasetKey=china.administrative");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdministrativeRegionDatasetManifestResponse>(
            cancellationToken))!;
    }

    private static async Task<string> LoginAsHostAdminAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var loginRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/auth/login")
        {
            Content = JsonContent.Create(
                new LoginRequest("admin", FullNetApiFactory.TestPassword)),
        };
        loginRequest.Headers.Add("Origin", "http://localhost");
        using var loginResponse = await client.SendAsync(loginRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, loginResponse.StatusCode);
        var token = await loginResponse.Content.ReadFromJsonAsync<TokenResponse>(
            cancellationToken);
        Assert.IsNotNull(token);
        return token.AccessToken;
    }

    private static HttpRequestMessage CreateBearerJsonRequest<T>(
        HttpMethod method,
        string path,
        string accessToken,
        T body)
    {
        var request = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }
}
