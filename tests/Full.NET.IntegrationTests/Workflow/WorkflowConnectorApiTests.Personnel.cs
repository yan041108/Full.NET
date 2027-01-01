using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Execution.Connectors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Full.NET.IntegrationTests.Workflow.WorkflowDurableDelayApiTests;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowConnectorApiTests
{
    /// <summary>初始表单故意指向发起人，审批和抄送必须只使用同步连接器已接纳的人员回执。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Connector_users_use_applied_response_for_approval_and_cc(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        var actor = Guid.CreateVersion7();
        var target = Guid.CreateVersion7();
        var choices = new[] { actor.ToString("D"), target.ToString("D") };
        var transport = new Transport { Next = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { data = new { recipients = new[] { target.ToString("D") } } })
        }) };
        var request = new WorkflowFormSchema(1, 1, [new("main", [new("subject", "text", true, new Dictionary<string, JsonElement>())])]);
        var response = new WorkflowFormSchema(1, 1, [new("main", [new("data.recipients", "checkbox", true,
            new Dictionary<string, JsonElement> { ["options"] = JsonSerializer.SerializeToElement(choices) })])]);
        var catalog = new WorkflowConnectorCatalog([new("directory.review", 1, new Uri("https://connector.example.org/review"),
            new HashSet<string> { "host" }, request, response, true, 2, 3, null)]);
        using var factory = new FullNetApiFactory(provider, connection, configureTestServices: services =>
        {
            services.Replace(ServiceDescriptor.Singleton(catalog));
            services.Replace(ServiceDescriptor.Singleton(new WorkflowConnectorHttpClient(_ => new HttpClient(transport, false), _ => null)));
        });
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        var owner = await factory.CreateHostIdentityAsync("remote-owner-" + actor.ToString("N"),
            [WorkflowPermissions.FormsCreate, WorkflowPermissions.FormsPublish, WorkflowPermissions.DefinitionsCreate,
             WorkflowPermissions.DefinitionsPublish, WorkflowPermissions.InstancesStart, WorkflowPermissions.TodosRead, WorkflowPermissions.CcRead],
            token, identityId: actor);
        var selected = await factory.CreateHostIdentityAsync("remote-user-" + target.ToString("N"),
            [WorkflowPermissions.TodosRead, WorkflowPermissions.CcRead], token, identityId: target);
        using var client = factory.CreateClientForHost("localhost");
        using var recipient = factory.CreateClientForHost("localhost");
        client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        recipient.DefaultRequestHeaders.Authorization = new("Bearer", selected.AccessToken);
        var form = await PostAsync(client, "/api/v1/workflow/forms", new { formKey = "remote." + actor.ToString("N"),
            draft = new { schemaVersion = 1, adapterVersion = 1, sections = new[] { new { sectionKey = "main", fields = new object[] {
                new { fieldKey = "title", fieldTypeKey = "text", required = true, constraints = new { } },
                new { fieldKey = "users", fieldTypeKey = "checkbox", required = false, constraints = new { options = choices } } } } } } },
            HttpStatusCode.Created);
        var version = (await PostAsync(client, $"/api/v1/workflow/forms/{form.GetProperty("id").GetGuid():D}/publish",
            new { expectedRevision = 1 })).GetProperty("id").GetGuid();
        var policy = new { sources = new[] { new { resolverKindKey = "connector_users", fieldKey = "users" } } };
        foreach (var copy in new[] { true, false })
        {
            var asset = await PublishNodesAsync(client, version, [
                Node("start", "start", new { nextNodeKeys = new[] { "lookup" } }),
                Node("lookup", "integration.trigger", new { nextNodeKeys = new[] { "receive" },
                    fieldPolicies = new { title = "readOnly", users = "editable" },
                    connectorPolicy = new { connectorKey = "directory.review", connectorVersion = 1,
                        inputFields = new { subject = "title" }, outputFields = new { users = "data.recipients" } } }),
                copy ? Node("receive", "notify.cc", new { nextNodeKeys = new[] { "end" }, recipientPolicy = policy })
                    : Node("receive", "human.approval", new { nextNodeKeys = new[] { "end" }, assigneePolicy = policy }),
                Node("end", "end", new { })]);
            var id = (await PostAsync(client, "/api/v1/workflow/instances", new { definitionVersionId = asset, businessType = "directory",
                businessId = Guid.NewGuid().ToString("N"), initialValues = new { title = "test", users = new[] { choices[0] } },
                idempotencyKey = Guid.NewGuid().ToString("N") }, HttpStatusCode.Created)).GetProperty("id").GetGuid();
            Assert.AreEqual(1, await ProcessAsync(factory));
            for (var index = 0; index < 4 && await WorkAsync(factory) > 0; index++) { }
            foreach (var reader in new[] { client, recipient })
            {
                var list = await reader.GetFromJsonAsync<JsonElement>(copy ? $"/api/v1/workflow/cc/mine?instanceId={id:D}" :
                    "/api/v1/workflow/todos/mine", token);
                var count = copy ? list.GetArrayLength() : list.GetProperty("items").EnumerateArray().Count(row => row.GetProperty("instanceId").GetGuid() == id);
                Assert.AreEqual(reader == recipient ? 1 : 0, count, list.GetRawText());
            }
        }
        Assert.AreEqual(2, transport.Bodies.Count);
        Assert.IsTrue(transport.Bodies.All(body => !body.Contains(choices[0], StringComparison.Ordinal)));
    }
}
