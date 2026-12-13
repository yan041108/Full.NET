using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Document.Contracts;
using Full.NET.Modules.Files.Contracts;

namespace Full.NET.IntegrationTests.Data;

/// <summary>验证 Host 根节点的空作用域、活动名称冲突以及删除后允许重建的数据库契约。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseActiveNameTests
{
    private const string Categories = "/api/v1/document/host/categories";
    private const string Tags = "/api/v1/document/host/tags";
    private const string Folders = "/api/v1/files/host-folders";

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Active_names_are_scoped_and_released_by_soft_delete(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct = deadline.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, ct);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await factory.InitializeAsync(ct, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var manager = await factory.CreateHostIdentityAsync("active-names", [
            HostDocumentCategoryPermissions.Read, HostDocumentCategoryPermissions.Create, HostDocumentCategoryPermissions.Delete,
            HostDocumentTagPermissions.Read, HostDocumentTagPermissions.Create, HostDocumentTagPermissions.Delete,
            HostFilePermissions.Read, HostFolderPermissions.Create, HostFolderPermissions.Update, HostFolderPermissions.Delete], ct);
        client.DefaultRequestHeaders.Authorization = new("Bearer", manager.AccessToken);
        await VerifyDocumentAsync(client, ct);
        await VerifyFoldersAsync(client, ct);

        // Host 接口不接受外部 TenantId。直接在隔离库测约束，排除应用查重掩盖索引缺失。
        await using var db = RelationalProvider.Create(provider, database.ConnectionString);
        await db.OpenAsync(ct);
        await VerifyScopeAsync(db, manager.UserId, ct);
    }

    private static async Task VerifyDocumentAsync(HttpClient client, CancellationToken ct)
    {
        var root = new CreateHostDocumentCategoryRequest("指南", null, 0);
        var category = await CreateCategoryAsync(root);
        await AssertConflictAsync(client, Categories, root, DocumentErrorCodes.CategoryNameExists, ct);
        var child = new CreateHostDocumentCategoryRequest(root.Name, category.Id, 0);
        var nested = await CreateCategoryAsync(child);
        await AssertConflictAsync(client, Categories, child, DocumentErrorCodes.CategoryNameExists, ct);
        await DeleteCategoryAsync(nested);
        var replacement = await CreateCategoryAsync(child);
        Assert.AreNotEqual(nested.Id, replacement.Id);
        await DeleteCategoryAsync(replacement);
        await DeleteCategoryAsync(category);
        Assert.AreNotEqual(category.Id, (await CreateCategoryAsync(root)).Id);

        var tag = new CreateHostDocumentTagRequest("产品说明");
        var first = await CreateTagAsync();
        await AssertConflictAsync(client, Tags, tag, DocumentErrorCodes.TagNameExists, ct);
        using var deleted = await client.PostAsJsonAsync($"{Tags}/{first.Id:D}/delete", new DeleteHostDocumentTagRequest(first.Version), ct);
        Assert.AreEqual(HttpStatusCode.OK, deleted.StatusCode);
        Assert.AreNotEqual(first.Id, (await CreateTagAsync()).Id);

        async Task<HostDocumentCategoryResponse> CreateCategoryAsync(CreateHostDocumentCategoryRequest request)
        {
            using var response = await client.PostAsJsonAsync(Categories, request, ct);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
            return (await response.Content.ReadFromJsonAsync<HostDocumentCategoryResponse>(ct))!;
        }

        async Task DeleteCategoryAsync(HostDocumentCategoryResponse item)
        {
            using var response = await client.PostAsJsonAsync($"{Categories}/{item.Id:D}/delete", new DeleteHostDocumentCategoryRequest(item.Version), ct);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        }

        async Task<HostDocumentTagResponse> CreateTagAsync()
        {
            using var response = await client.PostAsJsonAsync(Tags, tag, ct);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
            return (await response.Content.ReadFromJsonAsync<HostDocumentTagResponse>(ct))!;
        }
    }

    private static async Task VerifyFoldersAsync(HttpClient client, CancellationToken ct)
    {
        var root = new CreateHostFolderRequest(null, "资料", 0);
        var writers = await Task.WhenAll(client.PostAsJsonAsync(Folders, root, ct), client.PostAsJsonAsync(Folders, root, ct));
        using var first = writers[0];
        using var second = writers[1];
        var created = first.IsSuccessStatusCode ? first : second;
        Assert.AreEqual(HttpStatusCode.OK, created.StatusCode, await created.Content.ReadAsStringAsync(ct));
        await CheckConflictAsync(first.IsSuccessStatusCode ? second : first, FilesErrorCodes.FolderNameConflict, ct);
        var parent = (await created.Content.ReadFromJsonAsync<HostFolderResponse>(ct))!;
        var nested = new CreateHostFolderRequest(parent.Id, root.Name, 0);
        var child = await CreateFolderAsync(nested);
        await AssertConflictAsync(client, Folders, nested, FilesErrorCodes.FolderNameConflict, ct);
        var other = await CreateFolderAsync(new CreateHostFolderRequest(null, "其他", 0));
        await AssertConflictAsync(client, $"{Folders}/{other.Id:D}/update",
            new UpdateHostFolderRequest(other.Revision, root.Name, 1), FilesErrorCodes.FolderNameConflict, ct);
        await DeleteFolderAsync(child);
        var replacement = await CreateFolderAsync(nested);
        Assert.AreNotEqual(child.Id, replacement.Id);
        var children = await client.GetFromJsonAsync<HostFolderTreeNode[]>($"{Folders}/tree?parentId={parent.Id:D}", ct);
        Assert.IsNotNull(children);
        Assert.HasCount(1, children);
        Assert.AreEqual(replacement.Id, children[0].Id);
        await DeleteFolderAsync(replacement);
        await DeleteFolderAsync(parent);
        Assert.AreNotEqual(parent.Id, (await CreateFolderAsync(root)).Id);

        async Task<HostFolderResponse> CreateFolderAsync(CreateHostFolderRequest request)
        {
            using var response = await client.PostAsJsonAsync(Folders, request, ct);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
            return (await response.Content.ReadFromJsonAsync<HostFolderResponse>(ct))!;
        }

        async Task DeleteFolderAsync(HostFolderResponse item)
        {
            using var response = await client.PostAsJsonAsync($"{Folders}/{item.Id:D}/delete", new DeleteHostFolderRequest(item.Revision), ct);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }
    }

    private static async Task VerifyScopeAsync(DbConnection db, Guid actor, CancellationToken ct)
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        foreach (var sql in new[]
        {
            "INSERT INTO fn_document_category (Id, TenantId, Name, CreatedAtUtc) VALUES (@Id, @Tenant, 'shared', @Now)",
            "INSERT INTO fn_document_tag (Id, TenantId, Name, CreatedAtUtc) VALUES (@Id, @Tenant, 'shared', @Now)",
            """
            INSERT INTO fn_files_folder (Id, TenantId, Name, CreatedAtUtc, CreatedByUserId)
            VALUES (@Id, @Tenant, 'shared', @Now, @Actor)
            """
        })
        {
            Task<int> Insert(Guid? tenant) => db.ExecuteAsync(new CommandDefinition(sql,
                new { Id = Guid.CreateVersion7(), Tenant = tenant, Now = DateTime.UtcNow, Actor = actor }, cancellationToken: ct));
            Assert.AreEqual(1, await Insert(null));
            Assert.AreEqual(1, await Insert(first));
            Assert.AreEqual(1, await Insert(second));
            foreach (var tenant in new Guid?[] { null, first })
            {
                var error = await Assert.ThrowsAsync<DbException>(() => Insert(tenant));
                Assert.AreEqual(DataCommandFailureKind.UniqueConstraint, RelationalProvider.Classify(error));
            }
        }
    }

    private static async Task AssertConflictAsync<T>(HttpClient client, string path, T body, string code, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync(path, body, ct);
        await CheckConflictAsync(response, code, ct);
    }

    private static async Task CheckConflictAsync(HttpResponseMessage response, string code, CancellationToken ct)
    {
        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.AreEqual(code, problem.GetProperty("code").GetString());
    }
}
