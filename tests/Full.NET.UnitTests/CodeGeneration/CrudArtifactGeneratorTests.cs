using System.Globalization;
using System.Text.Json;
using Acme.Modules.Catalog.Generated;
using Full.NET.Data.Abstractions;
using Full.NET.Data.CodeGeneration.Generation;
using Full.NET.Data.CodeGeneration.Schema;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.CodeGeneration;

/// <summary>单元测试（代码生成）：Crud Artifact Generator。</summary>
[TestClass]
public sealed class CrudArtifactGeneratorTests
{
    [TestMethod]
    [DataRow("legacy")]
    [DataRow("explicit")]
    public void Generated_write_parameter_names_match_sql_when_column_name_differs(string mode)
    {
        var original = mode == "legacy" ? FullNetCrudSchemaTests.CreateProductSchema() : CreateExplicitLifecycleSchema();
        var columns = original.Columns.Select(column => column.ClrPropertyName == "Name"
            ? column with { DatabaseName = "DisplayName" } : column).ToArray();
        var schema = mode == "legacy" ? FullNetCrudSchemaTests.CreateProductSchema(columns: columns)
            : FullNetCrudSchema.CreateProject(original.OwnerKey, original.ModuleKey, original.EntityKey, original.DatabaseTableName,
                original.RootNamespace, original.ClrTypeName, original.ApiResourceName, original.PermissionResourceName,
                original.DataScope, original.EntityCapabilities, original.Scene, original.Relationships, columns);
        var artifacts = GenerateWithLayui(schema);
        var sql = Artifact(artifacts, "backend/ProductSql.g.cs");
        var feature = Artifact(artifacts, "backend/ProductFeature.g.cs");
        StringAssert.Contains(sql, "DisplayName AS Name");
        var assignment = System.Text.RegularExpressions.Regex.Match(sql, @"DisplayName\s*=\s*@(?<parameter>[A-Za-z_][A-Za-z0-9_]*)");
        Assert.IsTrue(assignment.Success);
        // 参数名可以采用物理名，关键是 SQL 占位符与绑定值一致，且取值仍来自 CLR 属性。
        var binding = $"[\"{assignment.Groups["parameter"].Value}\"] = request.Name";
        Assert.AreEqual(2, feature.Split(binding, StringSplitOptions.None).Length - 1,
            "创建和更新必须以 SQL 使用的同一参数名绑定 CLR 属性。");
    }

    [TestMethod]
    [DataRow("legacy")]
    [DataRow("explicit")]
    [DataRow("tree")]
    public void Generated_sql_parameters_have_static_shape(string mode)
    {
        var schema = mode switch
        {
            "legacy" => FullNetCrudSchemaTests.CreateProductSchema(),
            "tree" => CreateTreeSchema(),
            _ => CreateExplicitLifecycleSchema(),
        };
        var feature = Artifact(GenerateWithLayui(schema), "backend/ProductFeature.g.cs");
        var syntax = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(feature).GetRoot();
        Assert.AreEqual(0, syntax.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.AnonymousObjectCreationExpressionSyntax>().Count(),
            "生成的 SQL 参数必须能在禁止反射的 Native 执行器上绑定。");
    }

    [TestMethod]
    [DataRow("legacy")]
    [DataRow("explicit")]
    public void Generated_records_register_static_native_materializer(string mode)
    {
        var schema = mode == "legacy" ? FullNetCrudSchemaTests.CreateProductSchema() : CreateExplicitLifecycleSchema();
        var artifacts = GenerateWithLayui(schema);
        var record = Artifact(artifacts, "backend/ProductRecord.g.cs");
        var endpoint = Artifact(artifacts, "backend/ProductEndpoint.g.cs");
        StringAssert.Contains(record, "Register<ProductRecord>");
        var options = CSharpParseOptions.Default.WithPreprocessorSymbols("FULLNET_AOT_COMPILE");
        var registrations = CSharpSyntaxTree.ParseText(endpoint, options).GetRoot().DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation => invocation.Expression.ToString().EndsWith("Materializer.Register", StringComparison.Ordinal)).ToArray();
        Assert.HasCount(1, registrations, "只调用本次生成的唯一物化器，不能残留不存在的旧类型。");
        var registry = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src/BuildingBlocks/Full.NET.Data.Dapper/DapperAotMaterializerRegistry.cs"));
        var probe = $$"""
            global using System;
            global using System.Collections.Generic;
            namespace {{schema.RootNamespace}}.Generated;
            internal static class RegistrationProbe
            {
                internal static void Register() { {{registrations[0]}}; }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("GeneratedMaterializerProbe",
            new[] { record, registry, probe }.Select(source => CSharpSyntaxTree.ParseText(source, options)), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.HasCount(0, errors, string.Join(Environment.NewLine, errors.Select(error => error.ToString())));
    }

    [TestMethod]
    [DataRow(FullNetCrudOwnershipMode.None)]
    [DataRow(FullNetCrudOwnershipMode.OrganizationUnit)]
    public void Generated_queries_allow_static_domain_scope_customization(FullNetCrudOwnershipMode ownership)
    {
        var feature = Artifact(GenerateWithLayui(CreateExplicitLifecycleSchema(ownershipMode: ownership)), "backend/ProductFeature.g.cs");
        StringAssert.Contains(feature, "internal sealed partial class ProductQueryService(");
        if (ownership == FullNetCrudOwnershipMode.OrganizationUnit)
        {
            StringAssert.Contains(feature, "partial void ConfigureReadDataScope(");
            Assert.AreEqual(2, feature.Split("ConfigureReadDataScope(scope, currentUserId, ref filter);", StringSplitOptions.None).Length - 1);
        }
    }

    [TestMethod]
    [DataRow(FullNetCrudOwnershipMode.None)]
    [DataRow(FullNetCrudOwnershipMode.OrganizationUnit)]
    public void Explicit_crud_has_optional_domain_guards_before_writes(FullNetCrudOwnershipMode ownership)
    {
        var feature = Artifact(GenerateWithLayui(CreateExplicitLifecycleSchema(ownershipMode: ownership)), "backend/ProductFeature.g.cs");
        StringAssert.Contains(feature, "internal sealed partial class ProductManagementService(");
        foreach (var action in new[] { "Create", "Update", "Delete" })
        {
            StringAssert.Contains(feature, $"partial void Validate{action}Domain(");
            var start = feature.IndexOf($"private async Task<Result<ProductResponse>> {action}CoreAsync(", StringComparison.Ordinal);
            var guard = feature.IndexOf($"Validate{action}Domain(", start, StringComparison.Ordinal);
            var write = feature.IndexOf("var affectedRows = await commandExecutor.ExecuteAsync(", start, StringComparison.Ordinal);
            Assert.IsTrue(guard > start && guard < write, $"{action} guard must precede SQL write");
        }
    }

    [TestMethod]
    public void Generate_vue_edit_form_copies_only_editable_fields_and_resets_update_only_values()
    {
        var columns = FullNetCrudSchemaTests.CreateProductSchema().Columns.Select(column =>
            column.DatabaseName == "Description"
                ? column with { Ui = column.ResolvedUi with { IncludeInCreate = false, IncludeInUpdate = true } }
                : column).ToArray();
        var view = Artifact(GenerateWithLayui(FullNetCrudSchemaTests.CreateProductSchema(columns: columns)),
            "clients/vue/productsView.vue");
        Assert.IsFalse(view.Contains("Object.assign(editForm, item)", StringComparison.Ordinal));
        StringAssert.Contains(view, "const initialCreateForm = defaults; const initialEditForm = defaults;");
        StringAssert.Contains(view, "Object.assign(editForm, initialEditForm())");
        StringAssert.Contains(view, "description: item.description");
        StringAssert.Contains(view, "if (succeeded && ticket === editTicket");
        StringAssert.Contains(view, "disable: remove");
        StringAssert.Contains(view, "await remove(deleting.value)");
        Assert.IsFalse(view.Contains("await disable(deleting.value)", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("legacy")]
    [DataRow("lifecycle")]
    public void Generate_vue_pages_bind_requests_and_dialogs_to_current_context(string mode)
    {
        var schema = mode == "legacy"
            ? FullNetCrudSchemaTests.CreateProductSchema()
            : CreateExplicitLifecycleSchema();
        var artifacts = GenerateWithLayui(schema);
        var model = Artifact(artifacts, "clients/vue/products-page.generated.ts");
        var view = Artifact(artifacts, "clients/vue/productsView.vue");
        StringAssert.Contains(model, "contextKey: () => string;");
        StringAssert.Contains(model, "if (!request.current()) return false;");
        StringAssert.Contains(model, mode == "legacy"
            ? "api.list(nextPage, nextPageSize, { ...query }, request.signal)"
            : "api.list(nextPage, nextPageSize, frozenQuery, request.signal)");
        StringAssert.Contains(model, "onDeactivated(suspend)");
        StringAssert.Contains(model, "flush: 'sync'");
        StringAssert.Contains(view, "contextKey: () => JSON.stringify");
        StringAssert.Contains(view, "watch(scopeVersion");
        StringAssert.Contains(view, "cancelChange()");
    }

    private static IReadOnlyList<GeneratedArtifact> GenerateWithLayui(FullNetCrudSchema schema) =>
        CrudArtifactGenerator.Generate(schema, includeLayuiClientArtifacts: true);

    [TestMethod]
    [DataRow("legacy")]
    [DataRow("lifecycle")]
    [DataRow("organization")]
    public void Generate_declares_authentication_problem_metadata_on_every_protected_operation(string mode)
    {
        var schema = mode switch
        {
            "legacy" => FullNetCrudSchemaTests.CreateProductSchema(),
            "organization" => CreateExplicitLifecycleSchema(ownershipMode: FullNetCrudOwnershipMode.OrganizationUnit),
            _ => CreateExplicitLifecycleSchema(),
        };
        var endpoint = Artifact(GenerateWithLayui(schema), "backend/ProductEndpoint.g.cs");
        var operations = endpoint.Split(".WithName(", StringSplitOptions.None).Skip(1).ToArray();
        Assert.AreEqual(5, operations.Length);
        foreach (var operation in operations)
        {
            // 静态契约已有401/403，实际Endpoint元数据也必须逐操作声明。
            StringAssert.Contains(operation, ".ProducesProblem(StatusCodes.Status401Unauthorized)");
            StringAssert.Contains(operation, ".ProducesProblem(StatusCodes.Status403Forbidden)");
        }
    }

    [TestMethod]
    public void Generate_emits_sorted_unique_cross_stack_artifacts()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());

        CollectionAssert.AreEqual(
            new[]
            {
                "backend/ProductAuthorizationContributor.fragment.cs",
                "backend/ProductContracts.g.cs",
                "backend/ProductEndpoint.g.cs",
                "backend/ProductFeature.g.cs",
                "backend/ProductRecord.g.cs",
                "backend/ProductSql.g.cs",
                "clients/layui/products-page.generated.js",
                "clients/layui/products.generated.js",
                "clients/vue/products-page.generated.ts",
                "clients/vue/products.generated.ts",
                "clients/vue/productsView.vue",
                "contracts/openapi/products.generated.openapi.json",
                "reports/products.generation.json",
                "templates/migrations/MySql/CreateProduct.sql.template",
                "templates/migrations/Oracle/CreateProduct.sql.template",
                "templates/migrations/PostgreSql/CreateProduct.sql.template",
                "templates/migrations/SqlServer/CreateProduct.sql.template",
                "templates/tests/ProductMigrationIntegrationTests.cs.template",
            },
            artifacts.Select(artifact => artifact.RelativePath).ToArray());
        Assert.AreEqual(
            artifacts.Count,
            artifacts.Select(artifact => artifact.RelativePath)
                .Distinct(StringComparer.Ordinal)
                .Count());
        Assert.IsTrue(artifacts.All(artifact =>
            artifact.Content.EndsWith('\n')
            && !artifact.Content.Contains('\r', StringComparison.Ordinal)));

        var postgres = Artifact(artifacts, "templates/migrations/PostgreSql/CreateProduct.sql.template");
        var oracle = Artifact(artifacts, "templates/migrations/Oracle/CreateProduct.sql.template");
        StringAssert.Contains(postgres, "Id uuid NOT NULL");
        StringAssert.Contains(postgres, "CreatedAtUtc timestamptz(6) NOT NULL");
        StringAssert.Contains(oracle, "Id RAW(16) NOT NULL");
        StringAssert.Contains(oracle, "Version NUMBER(19) NOT NULL");
        foreach (var ddl in new[] { postgres, oracle })
            StringAssert.Contains(ddl, "CREATE INDEX IF NOT EXISTS IX_acme_catalog_product_TenantId_Id");

        var underscored = CrudArtifactGenerator.Generate(FullNetCrudSchema.CreateProject(
            ownerKey: "acme", moduleKey: "enterprise_request", entityKey: "product",
            databaseTableName: "acme_enterprise_request_product", rootNamespace: "Acme.Modules.Request",
            clrTypeName: "Product", apiResourceName: "products", permissionResourceName: "products",
            isTenantScoped: true, hasVersion: true,
            columns: FullNetCrudSchemaTests.CreateProductSchema().Columns));
        StringAssert.Contains(Artifact(underscored, "backend/ProductEndpoint.g.cs"), "enterpriseRequestListProducts");
        StringAssert.Contains(Artifact(underscored, "clients/vue/products.generated.ts"), "enterpriseRequestListProducts");
        StringAssert.Contains(Artifact(underscored, "contracts/openapi/products.generated.openapi.json"), "enterpriseRequestListProducts");
    }

    [TestMethod]
    public void Generate_explicit_scope_emits_paired_non_executable_migration_templates()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        var sqlServer = Artifact(
            artifacts,
            "templates/migrations/SqlServer/CreateProduct.sql.template");
        var mySql = Artifact(
            artifacts,
            "templates/migrations/MySql/CreateProduct.sql.template");

        StringAssert.Contains(
            sqlServer,
            "CREATE TABLE dbo.acme_catalog_product");
        StringAssert.Contains(sqlServer, "Id uniqueidentifier NOT NULL");
        StringAssert.Contains(
            sqlServer,
            "CONSTRAINT PK_acme_catalog_product PRIMARY KEY NONCLUSTERED (Id)");
        StringAssert.Contains(
            sqlServer,
            "CREATE CLUSTERED INDEX IX_acme_catalog_product_TenantId_Id");
        StringAssert.Contains(
            sqlServer,
            "ON dbo.acme_catalog_product(TenantId, Id)");

        StringAssert.Contains(
            mySql,
            "CREATE TABLE IF NOT EXISTS acme_catalog_product");
        StringAssert.Contains(mySql, "Id BINARY(16) NOT NULL");
        StringAssert.Contains(
            mySql,
            "CONSTRAINT PK_acme_catalog_product PRIMARY KEY (Id)");
        StringAssert.Contains(
            mySql,
            "KEY IX_acme_catalog_product_TenantId_Id (TenantId, Id)");
        Assert.IsFalse(
            mySql.Contains("char(36)", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public void SqlServer_tenant_index_has_an_independent_recovery_guard_after_table_creation()
    {
        var sql = Artifact(GenerateWithLayui(FullNetCrudSchemaTests.CreateProductSchema()),
            "templates/migrations/SqlServer/CreateProduct.sql.template");
        var tableEnd = sql.IndexOf("END;", StringComparison.Ordinal);
        var indexGuard = sql.IndexOf("IF NOT EXISTS", StringComparison.Ordinal);
        Assert.IsTrue(tableEnd >= 0 && indexGuard > tableEnd,
            "建表成功但索引未完成时，重跑必须独立探测并创建索引。");
        StringAssert.Contains(sql, "FROM sys.indexes");
        StringAssert.Contains(sql, "object_id = OBJECT_ID(N'dbo.acme_catalog_product', N'U')");
        StringAssert.Contains(sql, "name = N'IX_acme_catalog_product_TenantId_Id'");
    }

    [TestMethod]
    public void Generate_integration_template_targets_four_providers_and_exact_shape()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        var template = Artifact(
            artifacts,
            "templates/tests/ProductMigrationIntegrationTests.cs.template");

        StringAssert.Contains(template, "CreateSqlServerDatabaseAsync()");
        StringAssert.Contains(template, "CreateMySqlDatabaseAsync()");
        StringAssert.Contains(template, "[DataRow(DatabaseProvider.PostgreSql)]");
        StringAssert.Contains(template, "[DataRow(DatabaseProvider.Oracle)]");
        StringAssert.Contains(template, "table_schema = current_schema()");
        StringAssert.Contains(template, "FROM user_tab_columns");
        StringAssert.Contains(
            template,
            "TABLE_NAME = 'acme_catalog_product'");
        StringAssert.Contains(template, "Assert.AreEqual(7, columnCount);");
        StringAssert.Contains(template, "移除 .template 后缀");
    }

    [TestMethod]
    public void Generate_backend_contracts_and_sql_keep_crud_boundaries()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        var contracts = Artifact(artifacts, "backend/ProductContracts.g.cs");
        var sql = Artifact(artifacts, "backend/ProductSql.g.cs");

        StringAssert.Contains(contracts, "public sealed record ProductResponse(");
        StringAssert.Contains(contracts, "public sealed record CreateProductRequest(");
        StringAssert.Contains(contracts, "public sealed record UpdateProductRequest(");
        StringAssert.Contains(contracts, "public sealed record DisableProductRequest(");
        StringAssert.Contains(
            contracts,
            """[property: JsonPropertyName("displayName"), JsonRequired] string Name""");
        StringAssert.Contains(
            contracts,
            "Full.NET.Hosting.Serialization.StringInt64JsonConverter");
        StringAssert.Contains(contracts, "public const string Read = \"catalog.products.read\";");
        StringAssert.Contains(contracts, "public const string Write = \"catalog.products.write\";");

        StringAssert.Contains(sql, "FROM acme_catalog_product");
        StringAssert.Contains(sql, "OFFSET @Offset ROWS");
        StringAssert.Contains(sql, "FETCH NEXT @PageSize ROWS ONLY");
        StringAssert.Contains(sql, "LIMIT @PageSize OFFSET @Offset");
        StringAssert.Contains(sql, "INSERT INTO acme_catalog_product");
        StringAssert.Contains(sql, "WHERE Id = @Id");
        StringAssert.Contains(sql, "AND TenantId = @TenantId");
        StringAssert.Contains(sql, "AND Version = @Version");
        StringAssert.Contains(
            sql,
            "SET IsActive = 0,\n            Version = Version + 1");
        Assert.IsFalse(sql.Contains("SELECT *", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Generate_tenant_backend_feature_uses_fullnet_runtime_boundaries()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        var endpoint = Artifact(artifacts, "backend/ProductEndpoint.g.cs");
        var feature = Artifact(artifacts, "backend/ProductFeature.g.cs");
        var record = Artifact(artifacts, "backend/ProductRecord.g.cs");
        var sql = Artifact(artifacts, "backend/ProductSql.g.cs");

        StringAssert.Contains(
            record,
            "internal sealed record ProductRecord(");
        StringAssert.Contains(sql, "using Full.NET.Data.Abstractions;");
        StringAssert.Contains(
            sql,
            "SqlDataScope.TenantRequired");
        StringAssert.Contains(
            sql,
            "SqlTenantBinding.CurrentTenantId");
        StringAssert.Contains(
            sql,
            "\"catalog.list_products.sql_server\"");
        StringAssert.Contains(
            sql,
            "\"catalog.list_products.my_sql\"");

        StringAssert.Contains(feature, "IMultiResultQueryExecutor");
        StringAssert.Contains(
            feature,
            "ReadSingleOrDefaultAsync<long>()");
        StringAssert.Contains(feature, "ICommandTransaction");
        StringAssert.Contains(feature, "idGenerator.NewId()");
        StringAssert.Contains(feature, "EnsureTenantContext()");
        StringAssert.Contains(feature, "ProductErrorCodes.VersionConflict");

        StringAssert.Contains(
            endpoint,
            "MapGroup(\"/api/v1/catalog/products\")");
        StringAssert.Contains(endpoint, "ProductPermissions.Read");
        StringAssert.Contains(endpoint, "ProductPermissions.Write");
        StringAssert.Contains(endpoint, "Results.Created(");
        StringAssert.Contains(
            endpoint,
            "AddGeneratedProductFeature");
        StringAssert.Contains(
            endpoint,
            "MapGeneratedProductFeature");
        StringAssert.Contains(endpoint, ".WithTags(\"CatalogProducts\")");
        foreach (var operationId in new[]
        {
            "catalogListProducts",
            "catalogGetProduct",
            "catalogCreateProduct",
            "catalogUpdateProduct",
            "catalogDisableProduct",
        })
        {
            StringAssert.Contains(endpoint, $".WithName(\"{operationId}\")");
        }
        StringAssert.Contains(
            endpoint,
            "[JsonSerializable(typeof(PagedResult<ProductResponse>))]");
    }

    [TestMethod]
    public void Generate_non_tenant_schema_omits_runtime_feature_without_explicit_scope()
    {
        var source = FullNetCrudSchemaTests.CreateProductSchema();
        var schema = FullNetCrudSchema.CreateProject(
            source.OwnerKey,
            source.ModuleKey,
            source.EntityKey,
            source.DatabaseTableName,
            source.RootNamespace,
            source.ClrTypeName,
            source.ApiResourceName,
            source.PermissionResourceName,
            isTenantScoped: false,
            hasVersion: source.HasVersion,
            source.Columns
                .Where(column => column.DatabaseName != "TenantId")
                .ToArray());

        var paths = GenerateWithLayui(schema)
            .Select(artifact => artifact.RelativePath)
            .ToArray();

        Assert.IsFalse(paths.Contains(
            "backend/ProductEndpoint.g.cs",
            StringComparer.Ordinal));
        Assert.IsFalse(paths.Contains(
            "backend/ProductFeature.g.cs",
            StringComparer.Ordinal));
        Assert.IsFalse(paths.Contains(
            "backend/ProductRecord.g.cs",
            StringComparer.Ordinal));
        Assert.IsFalse(paths.Any(path =>
            path.StartsWith("templates/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Generate_host_scope_emits_host_only_runtime_without_tenant_binding()
    {
        var artifacts = GenerateWithLayui(
            CreateExplicitScopeSchema(FullNetCrudDataScope.HostOnly));
        var paths = artifacts
            .Select(artifact => artifact.RelativePath)
            .ToArray();
        var sql = Artifact(artifacts, "backend/ProductSql.g.cs");
        var feature = Artifact(artifacts, "backend/ProductFeature.g.cs");
        var migration = Artifact(
            artifacts,
            "templates/migrations/SqlServer/CreateProduct.sql.template");

        CollectionAssert.Contains(paths, "backend/ProductEndpoint.g.cs");
        CollectionAssert.Contains(paths, "backend/ProductFeature.g.cs");
        CollectionAssert.Contains(paths, "backend/ProductRecord.g.cs");
        StringAssert.Contains(sql, "SqlDataScope.HostOnly");
        StringAssert.Contains(sql, "SqlTenantBinding.None");
        Assert.IsFalse(sql.Contains("@TenantId", StringComparison.Ordinal));
        StringAssert.Contains(feature, "EnsureHostContext()");
        StringAssert.Contains(feature, "HostContextRequiredException");
        Assert.IsFalse(feature.Contains(
            "TenantContextMissingException",
            StringComparison.Ordinal));
        StringAssert.Contains(migration, "PRIMARY KEY CLUSTERED (Id)");
        Assert.IsFalse(
            migration.Contains("TenantId", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Generate_global_scope_emits_global_runtime_without_context_dependency()
    {
        var artifacts = GenerateWithLayui(
            CreateExplicitScopeSchema(FullNetCrudDataScope.Global));
        var sql = Artifact(artifacts, "backend/ProductSql.g.cs");
        var feature = Artifact(artifacts, "backend/ProductFeature.g.cs");
        var migration = Artifact(
            artifacts,
            "templates/migrations/MySql/CreateProduct.sql.template");

        StringAssert.Contains(sql, "SqlDataScope.Global");
        StringAssert.Contains(sql, "SqlTenantBinding.None");
        Assert.IsFalse(sql.Contains("@TenantId", StringComparison.Ordinal));
        Assert.IsFalse(feature.Contains(
            "ICurrentTenant",
            StringComparison.Ordinal));
        Assert.IsFalse(feature.Contains(
            "EnsureTenantContext",
            StringComparison.Ordinal));
        Assert.IsFalse(feature.Contains(
            "EnsureHostContext",
            StringComparison.Ordinal));
        Assert.IsFalse(
            migration.Contains("TenantId", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer, "catalog.list_products.sql_server")]
    [DataRow(DatabaseProvider.MySql, "catalog.list_products.my_sql")]
    [DataRow(DatabaseProvider.PostgreSql, "catalog.list_products.my_sql")]
    [DataRow(DatabaseProvider.Oracle, "catalog.list_products.my_sql")]
    public async Task Compiled_tenant_list_uses_one_provider_specific_round_trip(DatabaseProvider provider, string reference)
    {
        var productId = Guid.Parse("0198abcd-1234-7000-8000-000000000001");
        var tenantId = Guid.Parse("0198abcd-1234-7000-8000-000000000002");
        var executor = new RecordingMultiResultQueryExecutor(
            1,
            new ProductRecord(
                productId,
                tenantId,
                "Product",
                null,
                true,
                7,
                DateTimeOffset.UnixEpoch));
        var service = new ProductQueryService(
            RejectingQueryExecutor.Instance,
            executor,
            Options.Create(new DatabaseOptions
            {
                Provider = provider,
            }));

        var result = await service.ListAsync(3, 25);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(1, executor.CallCount);
        Assert.AreEqual(
            reference,
            executor.Statement?.Name);
        Assert.AreEqual(SqlDataScope.TenantRequired, executor.Statement?.Scope);
        Assert.AreEqual(
            SqlTenantBinding.CurrentTenantId,
            executor.Statement?.TenantBinding);
        Assert.AreEqual(50L, ReadParameter<long>(executor.Parameters!, "Offset"));
        Assert.AreEqual(25, ReadParameter<int>(executor.Parameters!, "PageSize"));
        Assert.AreEqual(productId, result.Value!.Items.Single().Id);
    }

    [TestMethod]
    public void Generate_clients_share_api_and_permission_contracts()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        var vue = Artifact(artifacts, "clients/vue/products.generated.ts");
        var layui = Artifact(artifacts, "clients/layui/products.generated.js");

        StringAssert.Contains(layui, "/api/v1/catalog/products");
        foreach (var content in new[] { vue, layui })
        {
            StringAssert.Contains(content, "catalog.products.read");
            StringAssert.Contains(content, "catalog.products.write");
        }

        Assert.IsFalse(vue.Contains("/api/v1/", StringComparison.Ordinal));
        Assert.IsFalse(vue.Contains("request<ProductResponse>", StringComparison.Ordinal));
        Assert.IsFalse(vue.Contains("export interface ProductResponse", StringComparison.Ordinal));
        StringAssert.Contains(vue, "catalogListProducts");
        StringAssert.Contains(vue, "catalogCreateProduct");
        StringAssert.Contains(vue, "catalogUpdateProduct");
        StringAssert.Contains(vue, "catalogDisableProduct");
        StringAssert.Contains(vue, "type ProductResponse");
        StringAssert.Contains(vue, "export function createProductsApi");
        StringAssert.Contains(
            vue,
            "disable: (id: string, input: DisableProductRequest, signal?: AbortSignal)");
        StringAssert.Contains(layui, "export function createProductsApi");
        StringAssert.Contains(layui, "disable(id, input)");
        StringAssert.Contains(layui, "jsonRequest('POST', input)");
    }

    [TestMethod]
    public void Generate_emits_standard_openapi_contract_for_client_generation()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        var openApiArtifact = artifacts.Single(artifact =>
            artifact.RelativePath == "contracts/openapi/products.generated.openapi.json");

        Assert.AreEqual(GeneratedArtifactKind.OpenApiContract, openApiArtifact.Kind);
        using var document = JsonDocument.Parse(openApiArtifact.Content);
        var root = document.RootElement;
        Assert.AreEqual("3.1.0", root.GetProperty("openapi").GetString());

        var paths = root.GetProperty("paths");
        var collectionPath = paths.GetProperty("/api/v1/catalog/products");
        Assert.AreEqual(
            "catalogListProducts",
            collectionPath.GetProperty("get").GetProperty("operationId").GetString());
        Assert.AreEqual(
            "catalogCreateProduct",
            collectionPath.GetProperty("post").GetProperty("operationId").GetString());
        var itemPath = paths.GetProperty("/api/v1/catalog/products/{productId}");
        Assert.AreEqual(
            "catalogUpdateProduct",
            itemPath.GetProperty("put").GetProperty("operationId").GetString());
        Assert.AreEqual(
            "catalogDisableProduct",
            paths.GetProperty("/api/v1/catalog/products/{productId}/disable")
                .GetProperty("post")
                .GetProperty("operationId")
                .GetString());
        CollectionAssert.AreEqual(
            new[] { "CatalogProducts" },
            collectionPath.GetProperty("get").GetProperty("tags")
                .EnumerateArray().Select(item => item.GetString()).ToArray());

        var schemas = root.GetProperty("components").GetProperty("schemas");
        foreach (var schemaName in new[]
        {
            "ProductResponse",
            "CreateProductRequest",
            "UpdateProductRequest",
            "DisableProductRequest",
            "PagedResultOfProductResponse",
            "ProblemDetails",
        })
        {
            Assert.IsTrue(schemas.TryGetProperty(schemaName, out _),
                $"生成 OpenAPI 缺少 Schema：{schemaName}");
        }
    }

    [TestMethod]
    public void Generate_page_models_reuse_clients_and_guard_write_actions()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        var vue = Artifact(
            artifacts,
            "clients/vue/products-page.generated.ts");
        var layui = Artifact(
            artifacts,
            "clients/layui/products-page.generated.js");

        StringAssert.Contains(vue, "from './products.generated';");
        StringAssert.Contains(vue, "export function useProductPage");
        StringAssert.Contains(
            vue,
            "Omit<UpdateProductRequest, 'version'>");
        StringAssert.Contains(vue, "productPermissions.write");
        StringAssert.Contains(vue, "version: item.version");
        StringAssert.Contains(
            vue,
            "'client.catalog_products_load_failed'");
        StringAssert.Contains(
            vue,
            "'client.catalog_products_operation_failed'");

        StringAssert.Contains(layui, "from './products.generated.js';");
        StringAssert.Contains(
            layui,
            "export function createProductPageModel");
        StringAssert.Contains(layui, "productPermissions.write");
        StringAssert.Contains(layui, "version: item.version");
        StringAssert.Contains(
            layui,
            "'client.catalog_products_load_failed'");
        StringAssert.Contains(
            layui,
            "'client.catalog_products_operation_failed'");

        foreach (var content in new[] { vue, layui })
        {
            Assert.IsFalse(
                content.Contains("router", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(
                content.Contains("menu", StringComparison.OrdinalIgnoreCase));
        }
    }

    [TestMethod]
    public void Generate_page_models_use_explicit_id_and_version_json_names()
    {
        var columns = FullNetCrudSchemaTests.CreateProductSchema().Columns
            .Select(column => column.DatabaseName switch
            {
                "Id" => column with { JsonPropertyName = "productId" },
                "Version" => column with { JsonPropertyName = "rowVersion" },
                _ => column,
            })
            .ToArray();
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema(columns: columns));
        var vue = Artifact(
            artifacts,
            "clients/vue/products-page.generated.ts");
        var layui = Artifact(
            artifacts,
            "clients/layui/products-page.generated.js");

        StringAssert.Contains(
            vue,
            "Omit<UpdateProductRequest, 'rowVersion'>");
        StringAssert.Contains(vue, "item.productId");
        StringAssert.Contains(vue, "rowVersion: item.rowVersion");
        StringAssert.Contains(layui, "item.productId");
        StringAssert.Contains(layui, "rowVersion: item.rowVersion");
    }

    [TestMethod]
    public void Generate_report_preserves_explicit_cross_stack_names()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        using var report = JsonDocument.Parse(Artifact(
            artifacts,
            "reports/products.generation.json"));

        var root = report.RootElement;
        Assert.AreEqual("acme_catalog_product", root.GetProperty("databaseTableName").GetString());
        Assert.AreEqual("Product", root.GetProperty("clrTypeName").GetString());
        Assert.AreEqual("products", root.GetProperty("apiResourceName").GetString());
        var nameColumn = root.GetProperty("columns").EnumerateArray().Single(column =>
            column.GetProperty("databaseName").GetString() == "Name");
        Assert.AreEqual("Name", nameColumn.GetProperty("clrPropertyName").GetString());
        Assert.AreEqual("displayName", nameColumn.GetProperty("jsonPropertyName").GetString());
    }

    [TestMethod]
    public void Generate_report_marks_legacy_entity_capability_shape()
    {
        var legacyArtifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());

        using var legacyReport = JsonDocument.Parse(Artifact(
            legacyArtifacts,
            "reports/products.generation.json"));

        Assert.IsTrue(legacyReport.RootElement
            .GetProperty("usesLegacyEntityCapabilities")
            .GetBoolean());
        Assert.AreEqual(
            "disable",
            legacyReport.RootElement
                .GetProperty("legacyLifecycle")
                .GetString());
        Assert.AreEqual(
            JsonValueKind.Null,
            legacyReport.RootElement
                .GetProperty("entityCapabilities")
                .ValueKind);
        Assert.AreEqual(
            "single",
            legacyReport.RootElement.GetProperty("scene").GetString());
        Assert.AreEqual(
            "tenant.required",
            legacyReport.RootElement.GetProperty("dataScope").GetString());
    }

    [TestMethod]
    public void Generate_explicit_soft_delete_controls_audit_and_lifecycle_fields_on_the_server()
    {
        var artifacts = GenerateWithLayui(
            CreateExplicitLifecycleSchema());
        var contracts = Artifact(artifacts, "backend/ProductContracts.g.cs");
        var feature = Artifact(artifacts, "backend/ProductFeature.g.cs");
        var endpoint = Artifact(artifacts, "backend/ProductEndpoint.g.cs");
        var sql = Artifact(artifacts, "backend/ProductSql.g.cs");
        var vue = Artifact(artifacts, "clients/vue/products.generated.ts");
        var vuePage = Artifact(
            artifacts,
            "clients/vue/products-page.generated.ts");
        var layui = Artifact(
            artifacts,
            "clients/layui/products.generated.js");
        var layuiPage = Artifact(
            artifacts,
            "clients/layui/products-page.generated.js");
        using var report = JsonDocument.Parse(Artifact(
            artifacts,
            "reports/products.generation.json"));

        StringAssert.Contains(
            sql,
            "WHERE Id = @Id\n"
            + "            AND TenantId = @TenantId\n"
            + "            AND Version = @Version\n"
            + "            AND IsDeleted = 0;");
        StringAssert.Contains(
            sql,
            "SET IsDeleted = 1,\n"
            + "            DeletedAtUtc = @DeletedAtUtc,\n"
            + "            DeletedById = @DeletedById,\n"
            + "            Version = Version + 1");
        StringAssert.Contains(sql, "AND IsDeleted = 0");
        StringAssert.Contains(feature, "[\"CreatedById\"] = actorUserId");
        StringAssert.Contains(feature, "[\"UpdatedById\"] = actorUserId");
        StringAssert.Contains(feature, "[\"DeletedById\"] = actorUserId");
        StringAssert.Contains(feature, "[\"DeletedAtUtc\"] = clock.UtcNow");
        StringAssert.Contains(endpoint, "ClaimsPrincipal principal");
        StringAssert.Contains(endpoint, "FullNetIdentityClaimTypes.Subject");
        StringAssert.Contains(endpoint, "MapPost(\"/{productId:guid}/delete\"");
        StringAssert.Contains(
            vue,
            "update: (id: string, input: UpdateProductRequest, signal?: AbortSignal)");
        StringAssert.Contains(
            vue,
            "delete: (id: string, input: DeleteProductRequest, signal?: AbortSignal)");
        StringAssert.Contains(vuePage, "version: item.version");
        StringAssert.Contains(layui, "update(id, input)");
        StringAssert.Contains(layui, "delete(id, input)");
        StringAssert.Contains(layuiPage, "version: item.version");
        Assert.AreEqual(
            "soft.delete",
            report.RootElement
                .GetProperty("entityCapabilities")
                .GetProperty("deleteMode")
                .GetString());
        Assert.AreEqual(
            "none",
            report.RootElement
                .GetProperty("entityCapabilities")
                .GetProperty("ownershipMode")
                .GetString());
        var createContractStart = contracts.IndexOf(
            "public sealed record CreateProductRequest(",
            StringComparison.Ordinal);
        var createContractEnd = contracts.IndexOf(
            "public sealed record UpdateProductRequest(",
            createContractStart,
            StringComparison.Ordinal);
        var createContract = contracts[
            createContractStart..createContractEnd];
        foreach (var serverControlledField in new[]
        {
            "CreatedAtUtc",
            "CreatedById",
            "UpdatedAtUtc",
            "UpdatedById",
            "IsDeleted",
            "DeletedAtUtc",
            "DeletedById",
            "Version",
            "TenantId",
        })
        {
            Assert.IsFalse(createContract.Contains(
                serverControlledField,
                StringComparison.Ordinal));
        }
        Assert.IsFalse(sql.Contains("IsActive", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Generate_immutable_entity_omits_update_and_delete_entry_points()
    {
        var artifacts = GenerateWithLayui(
            CreateImmutableSchema());
        var contracts = Artifact(artifacts, "backend/ProductContracts.g.cs");
        var endpoint = Artifact(artifacts, "backend/ProductEndpoint.g.cs");
        var vue = Artifact(artifacts, "clients/vue/products.generated.ts");
        var vuePage = Artifact(
            artifacts,
            "clients/vue/products-page.generated.ts");
        var layui = Artifact(
            artifacts,
            "clients/layui/products.generated.js");
        var layuiPage = Artifact(
            artifacts,
            "clients/layui/products-page.generated.js");

        StringAssert.Contains(contracts, "CreateProductRequest");
        Assert.IsFalse(contracts.Contains(
            "UpdateProductRequest",
            StringComparison.Ordinal));
        Assert.IsFalse(endpoint.Contains("MapPut(", StringComparison.Ordinal));
        Assert.IsFalse(endpoint.Contains("/delete", StringComparison.Ordinal));
        Assert.IsFalse(endpoint.Contains("/disable", StringComparison.Ordinal));
        Assert.IsFalse(vue.Contains("update: (id", StringComparison.Ordinal));
        Assert.IsFalse(vue.Contains("delete: (id", StringComparison.Ordinal));
        Assert.IsFalse(vue.Contains("disable: (id", StringComparison.Ordinal));
        Assert.IsFalse(vuePage.Contains(
            "async function update",
            StringComparison.Ordinal));
        Assert.IsFalse(vuePage.Contains(
            "async function remove",
            StringComparison.Ordinal));
        Assert.IsFalse(layui.Contains("update(", StringComparison.Ordinal));
        Assert.IsFalse(layui.Contains("delete(", StringComparison.Ordinal));
        Assert.IsFalse(layuiPage.Contains(
            "async function update",
            StringComparison.Ordinal));
        Assert.IsFalse(layuiPage.Contains(
            "async function remove",
            StringComparison.Ordinal));
    }

    [TestMethod]
    public void Generate_tree_emits_parent_scope_and_cycle_guards()
    {
        var artifacts = GenerateWithLayui(CreateTreeSchema());
        var feature = Artifact(artifacts, "backend/ProductFeature.g.cs");
        var vueView = Artifact(artifacts, "clients/vue/productsView.vue");

        StringAssert.Contains(feature, "EnsureTreeParentAsync");
        StringAssert.Contains(feature, "ParentCycle");
        StringAssert.Contains(feature, "for (var depth = 0; depth < 32; depth++)");
        StringAssert.Contains(vueView, "useProductPage");
        Assert.AreEqual(
            GeneratedArtifactKind.VueView,
            artifacts.Single(artifact =>
                artifact.RelativePath == "clients/vue/productsView.vue").Kind);
    }

    [TestMethod]
    public void Generate_vue_view_adapts_readonly_rows_to_element_plus_table_slots()
    {
        var artifacts = GenerateWithLayui(CreateHardDeleteSchema());
        var vueView = Artifact(artifacts, "clients/vue/productsView.vue");

        StringAssert.Contains(vueView, ":data=\"[...items]\"");
        StringAssert.Contains(vueView, "async function openEdit(row: unknown): Promise<void>");
        StringAssert.Contains(vueView, "const item = resolveRow(row);");
        StringAssert.Contains(vueView, "return items.value.find(candidate => candidate.id === row.id);");
        StringAssert.Contains(vueView, "function openDelete(row: unknown): void");
        StringAssert.Contains(vueView, "async function confirmDelete(): Promise<void>");
    }

    [TestMethod]
    public void Generate_explicit_navigation_uses_unique_vue_route_identity()
    {
        var artifacts = GenerateWithLayui(CreateHardDeleteSchema());
        var navigation = Artifact(artifacts, "backend/ProductAuthorizationContributor.fragment.cs");

        StringAssert.Contains(navigation, "new NavigationDefinition(\n    \"m7-catalog-products\",\n    null,\n    \"m7-catalog-products\",\n    \"/catalog/products\",\n    \"m7-catalog-products\",");
        foreach (var action in new[] { "create", "update", "disable" })
        {
            StringAssert.Contains(navigation,
                $"\"catalog.products.{action}\",\n    \"m7-catalog-products\",");
        }
    }

    [TestMethod]
    public void Generate_explicit_navigation_distinguishes_module_and_resource_boundaries()
    {
        var reference = CreateHardDeleteSchema();
        FullNetCrudSchema Schema(string moduleKey, string resource) =>
            FullNetCrudSchema.CreateProject(
                ownerKey: "acme", moduleKey, entityKey: "product",
                databaseTableName: $"acme_{moduleKey}_product",
                rootNamespace: "Acme.Modules.Catalog", clrTypeName: "Product",
                apiResourceName: resource, permissionResourceName: "products",
                reference.DataScope, reference.EntityCapabilities,
                FullNetCrudScene.Single, [], reference.Columns);

        var first = CrudAuthorizationContributorFragmentGenerator.Generate(Schema("a_b", "c"));
        var second = CrudAuthorizationContributorFragmentGenerator.Generate(Schema("a", "b-c"));
        StringAssert.Contains(first, "new NavigationDefinition(\n    \"m3-a-b-c\",");
        StringAssert.Contains(second, "new NavigationDefinition(\n    \"m1-a-b-c\",");
    }

    [TestMethod]
    public void Generate_explicit_hard_delete_uses_physical_delete_without_soft_delete_fields()
    {
        var artifacts = GenerateWithLayui(
            CreateHardDeleteSchema());
        var sql = Artifact(artifacts, "backend/ProductSql.g.cs");

        StringAssert.Contains(sql, "DELETE FROM acme_catalog_product");
        StringAssert.Contains(sql, "AND Version = @Version");
        Assert.IsFalse(sql.Contains("IsDeleted", StringComparison.Ordinal));
        Assert.IsFalse(sql.Contains("DeletedAtUtc", StringComparison.Ordinal));
        Assert.IsFalse(sql.Contains("DeletedById", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("legacy")]
    [DataRow("hard-delete")]
    public void Generate_vue_requires_confirmation_before_destructive_action(string mode)
    {
        var schema = mode == "legacy"
            ? FullNetCrudSchemaTests.CreateProductSchema()
            : CreateHardDeleteSchema();
        var view = Artifact(GenerateWithLayui(schema), "clients/vue/productsView.vue");

        StringAssert.Contains(view, "const deleteOpen = ref(false);");
        StringAssert.Contains(view, "@click=\"openDelete(row)\"");
        StringAssert.Contains(view, "v-model=\"deleteOpen\" :title=\"t('generatedCrud.confirmRemove')\"");
        StringAssert.Contains(view, "--el-color-danger: #b42318");
        StringAssert.Contains(view, "@click=\"confirmDelete\"");
        if (mode == "hard-delete")
        {
            StringAssert.Contains(view, "t('generatedCrud.irreversibleRemove')");
        }
        else
        {
            StringAssert.Contains(view, "t('generatedCrud.removePrompt')");
            Assert.IsFalse(view.Contains("t('generatedCrud.irreversibleRemove')", StringComparison.Ordinal));
        }
        Assert.IsFalse(view.Contains("@click=\"removeRow(row)\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Generate_explicit_dual_provider_templates_emit_only_declared_lifecycle_columns()
    {
        var artifacts = GenerateWithLayui(
            CreateExplicitLifecycleSchema());
        var sqlServer = Artifact(
            artifacts,
            "templates/migrations/SqlServer/CreateProduct.sql.template");
        var mySql = Artifact(
            artifacts,
            "templates/migrations/MySql/CreateProduct.sql.template");

        foreach (var template in new[] { sqlServer, mySql })
        {
            StringAssert.Contains(template, "IsDeleted");
            StringAssert.Contains(template, "DeletedAtUtc");
            StringAssert.Contains(template, "DeletedById");
            StringAssert.Contains(template, "CreatedById");
            StringAssert.Contains(template, "UpdatedById");
            Assert.IsFalse(template.Contains(
                "IsActive",
                StringComparison.Ordinal));
            Assert.IsFalse(template.Contains(
                "OrganizationUnitId",
                StringComparison.Ordinal));
        }
    }

    [TestMethod]
    public void Generate_rejects_relational_ownership_until_aggregate_semantics_exist()
    {
        var relationship = new FullNetCrudRelationship(
            PrincipalEntityKey: "product",
            PrincipalColumnName: "Id",
            PrincipalDataScope: FullNetCrudDataScope.TenantRequired,
            DependentEntityKey: "product_item",
            DependentColumnName: "ProductId",
            DependentDataScope: FullNetCrudDataScope.TenantRequired);
        var relational = CreateExplicitLifecycleSchema(
            scene: FullNetCrudScene.MasterDetail,
            relationships: [relationship]);

        var relationalError = Assert.ThrowsExactly<NotSupportedException>(() =>
            GenerateWithLayui(relational));

        StringAssert.Contains(relationalError.Message, "聚合事务");
    }

    [TestMethod]
    public void Generate_master_detail_with_explicit_composite_and_cascade_emits_guards()
    {
        var relationship = new FullNetCrudRelationship(
            PrincipalEntityKey: "product",
            PrincipalColumnName: "Id",
            PrincipalDataScope: FullNetCrudDataScope.TenantRequired,
            DependentEntityKey: "product_item",
            DependentColumnName: "ProductId",
            DependentDataScope: FullNetCrudDataScope.TenantRequired,
            CompositeKeyColumnNames: ["ProductId"],
            CascadeDelete: true,
            DependentSchema: Full.NET.Tests.CodeGeneration.CodeGenerationRemediationSchemas.ProductItem());
        var artifacts = GenerateWithLayui(
            CreateExplicitLifecycleSchema(
                scene: FullNetCrudScene.MasterDetail,
                relationships: [relationship]));
        var feature = Artifact(artifacts, "backend/ProductFeature.g.cs");
        var contracts = Artifact(artifacts, "backend/ProductContracts.g.cs");
        var endpoint = Artifact(artifacts, "backend/ProductEndpoint.g.cs");

        StringAssert.Contains(feature, "CascadeDeleteDependentsAsync");
        StringAssert.Contains(contracts, "public const string Create");
        StringAssert.Contains(contracts, "catalog.products.create");
        StringAssert.Contains(endpoint, "ProductPermissions.Create");
        StringAssert.Contains(endpoint, "ProductPermissions.Update");
        StringAssert.Contains(endpoint, "ProductPermissions.Disable");
        Assert.IsFalse(contracts.Contains(
            "public const string Write",
            StringComparison.Ordinal));
    }

    [TestMethod]
    public void Generate_rejects_cross_scope_relationships()
    {
        var relationship = new FullNetCrudRelationship(
            PrincipalEntityKey: "product",
            PrincipalColumnName: "Id",
            PrincipalDataScope: FullNetCrudDataScope.HostOnly,
            DependentEntityKey: "product_item",
            DependentColumnName: "ProductId",
            DependentDataScope: FullNetCrudDataScope.TenantRequired,
            CompositeKeyColumnNames: ["ProductId"],
            CascadeDelete: false);
        var error = Assert.ThrowsExactly<ArgumentException>(() =>
            CreateExplicitLifecycleSchema(
                scene: FullNetCrudScene.MasterDetail,
                relationships: [relationship]));

        StringAssert.Contains(error.Message, "跨数据作用域");
    }

    [TestMethod]
    public void Generate_organization_owned_soft_delete_emits_authorization_and_scope_fragments()
    {
        var artifacts = GenerateWithLayui(
            CreateExplicitLifecycleSchema(
                ownershipMode: FullNetCrudOwnershipMode.OrganizationUnit));
        var contracts = Artifact(artifacts, "backend/ProductContracts.g.cs");
        var feature = Artifact(artifacts, "backend/ProductFeature.g.cs");
        var endpoint = Artifact(artifacts, "backend/ProductEndpoint.g.cs");
        var sql = Artifact(artifacts, "backend/ProductSql.g.cs");
        var sqlServer = Artifact(
            artifacts,
            "templates/migrations/SqlServer/CreateProduct.sql.template");
        var vue = Artifact(artifacts, "clients/vue/products.generated.ts");

        StringAssert.Contains(feature, "IOrganizationOwnedEntityWriteAuthorizer writeAuthorizer");
        StringAssert.Contains(feature, "IDataScopeSqlFilterBuilder dataScopeFilterBuilder");
        StringAssert.Contains(feature, "EnsureCanWriteAsync");
        StringAssert.Contains(feature, "[\"OrganizationUnitId\"] = organizationUnitId");
        StringAssert.Contains(feature, "BuildOrganizationUnitFilter");
        Assert.IsFalse(feature.Contains("GetProperties()", StringComparison.Ordinal));
        StringAssert.Contains(feature, "query.Parameters(offset, pageSize, databaseOptions.Value.Provider)");
        StringAssert.Contains(sql, "CountStatement");
        StringAssert.Contains(sql, "ListSqlServerStatement");
        StringAssert.Contains(endpoint, "OrganizationRequestHeaders.OrganizationUnitId");
        StringAssert.Contains(endpoint, "TryResolveOrganizationUnitId");
        StringAssert.Contains(sqlServer, "OrganizationUnitId");
        var createContractStart = contracts.IndexOf(
            "public sealed record CreateProductRequest(",
            StringComparison.Ordinal);
        var createContractEnd = contracts.IndexOf(
            "public sealed record UpdateProductRequest(",
            createContractStart,
            StringComparison.Ordinal);
        var createContract = contracts[
            createContractStart..createContractEnd];
        Assert.IsFalse(createContract.Contains(
            "OrganizationUnitId",
            StringComparison.Ordinal));
    }

    [TestMethod]
    public void Generate_tree_scene_succeeds_when_organization_unit_owned()
    {
        var artifacts = GenerateWithLayui(
            CreateExplicitLifecycleSchema(
                scene: FullNetCrudScene.Tree,
                ownershipMode: FullNetCrudOwnershipMode.OrganizationUnit));

        StringAssert.Contains(
            Artifact(artifacts, "backend/ProductFeature.g.cs"),
            "EnsureTreeParentAsync");
        StringAssert.Contains(
            Artifact(artifacts, "backend/ProductFeature.g.cs"),
            "OrganizationUnitId");
    }

    [TestMethod]
    public void Generate_rejects_relational_scene_even_when_organization_unit_owned()
    {
        var relationship = new FullNetCrudRelationship(
            PrincipalEntityKey: "product",
            PrincipalColumnName: "Id",
            PrincipalDataScope: FullNetCrudDataScope.TenantRequired,
            DependentEntityKey: "product_item",
            DependentColumnName: "ProductId",
            DependentDataScope: FullNetCrudDataScope.TenantRequired);
        var relational = CreateExplicitLifecycleSchema(
            scene: FullNetCrudScene.MasterDetail,
            relationships: [relationship],
            ownershipMode: FullNetCrudOwnershipMode.OrganizationUnit);

        var error = Assert.ThrowsExactly<NotSupportedException>(() =>
            GenerateWithLayui(relational));

        StringAssert.Contains(error.Message, "聚合事务");
    }

    [TestMethod]
    public void Generate_builds_valid_client_identifier_for_kebab_case_resource()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema(
                apiResourceName: "product-items"));

        StringAssert.Contains(
            Artifact(artifacts, "clients/vue/product-items.generated.ts"),
            "export function createProductItemsApi");
        StringAssert.Contains(
            Artifact(artifacts, "clients/layui/product-items.generated.js"),
            "export function createProductItemsApi");
        StringAssert.Contains(
            Artifact(
                artifacts,
                "clients/vue/product-items-page.generated.ts"),
            "from './product-items.generated';");
        StringAssert.Contains(
            Artifact(
                artifacts,
                "clients/layui/product-items-page.generated.js"),
            "from './product-items.generated.js';");
    }

    [TestMethod]
    public void Generate_uses_string_wire_format_for_int64_and_decimal()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema(
                columns:
                [
                    new("Id", "Id", "id", FullNetScalarType.Uuid),
                    new(
                        "TenantId",
                        "TenantId",
                        "tenantId",
                        FullNetScalarType.Uuid),
                    new(
                        "Name",
                        "Name",
                        "displayName",
                        FullNetScalarType.String,
                        MaxLength: 200),
                    new(
                        "Price",
                        "Price",
                        "price",
                        FullNetScalarType.Decimal,
                        NumericPrecision: 18,
                        NumericScale: 2),
                    new(
                        "IsActive",
                        "IsActive",
                        "isActive",
                        FullNetScalarType.Boolean),
                    new(
                        "Version",
                        "Version",
                        "version",
                        FullNetScalarType.Int64),
                    new(
                        "CreatedAtUtc",
                        "CreatedAtUtc",
                        "createdAtUtc",
                        FullNetScalarType.DateTimeUtc),
                ]));
        var contracts = Artifact(artifacts, "backend/ProductContracts.g.cs");
        var sqlServerMigration = Artifact(
            artifacts,
            "templates/migrations/SqlServer/CreateProduct.sql.template");
        var mySqlMigration = Artifact(
            artifacts,
            "templates/migrations/MySql/CreateProduct.sql.template");
        using var report = JsonDocument.Parse(Artifact(
            artifacts,
            "reports/products.generation.json"));
        using var openApi = JsonDocument.Parse(Artifact(
            artifacts,
            "contracts/openapi/products.generated.openapi.json"));
        var priceReport = report.RootElement
            .GetProperty("columns")
            .EnumerateArray()
            .Single(column =>
                column.GetProperty("databaseName").GetString() == "Price");

        var responseProperties = openApi.RootElement
            .GetProperty("components")
            .GetProperty("schemas")
            .GetProperty("ProductResponse")
            .GetProperty("properties");
        Assert.AreEqual(
            "string",
            responseProperties.GetProperty("price").GetProperty("type").GetString());
        Assert.AreEqual(
            "string",
            responseProperties.GetProperty("version").GetProperty("type").GetString());
        StringAssert.Contains(
            contracts,
            """JsonRequired, JsonConverter(typeof(Full.NET.Hosting.Serialization.StringDecimalJsonConverter))] decimal Price""");
        StringAssert.Contains(
            sqlServerMigration,
            "Price decimal(18, 2) NOT NULL");
        StringAssert.Contains(
            mySqlMigration,
            "Price decimal(18, 2) NOT NULL");
        Assert.IsFalse(sqlServerMigration.Contains(
            "precision required",
            StringComparison.Ordinal));
        Assert.AreEqual(
            18,
            priceReport.GetProperty("numericPrecision").GetInt32());
        Assert.AreEqual(
            2,
            priceReport.GetProperty("numericScale").GetInt32());
    }

    [TestMethod]
    public void Compiled_contract_honors_explicit_json_names_and_safe_int64_wire_format()
    {
        const long version = 9_007_199_254_740_993;
        var response = new ProductResponse(
            Guid.Parse("0198abcd-1234-7000-8000-000000000001"),
            Guid.Parse("0198abcd-1234-7000-8000-000000000002"),
            "精确名称",
            null,
            true,
            version,
            DateTimeOffset.Parse(
                "2026-07-29T00:00:00+00:00",
                CultureInfo.InvariantCulture));

        var json = JsonSerializer.Serialize(response);

        using var serialized = JsonDocument.Parse(json);
        Assert.AreEqual(
            "精确名称",
            serialized.RootElement.GetProperty("displayName").GetString());
        Assert.AreEqual(
            "9007199254740993",
            serialized.RootElement.GetProperty("version").GetString());
        Assert.AreEqual(
            JsonValueKind.Null,
            serialized.RootElement.GetProperty("description").ValueKind);
        var update = JsonSerializer.Deserialize<UpdateProductRequest>(
            """
            {
              "displayName": "更新名称",
              "isActive": true,
              "version": "9007199254740993"
            }
            """);
        Assert.IsNotNull(update);
        Assert.AreEqual(version, update.Version);
        Assert.AreEqual("更新名称", update.Name);
    }

    [TestMethod]
    public void Generate_is_byte_stable_across_repetition_and_current_culture()
    {
        var schema = FullNetCrudSchemaTests.CreateProductSchema();
        var first = GenerateWithLayui(schema);
        IReadOnlyList<GeneratedArtifact> second;
        using (new CultureScope("tr-TR"))
        {
            second = GenerateWithLayui(schema);
        }

        CollectionAssert.AreEqual(
            first.Select(SerializeArtifact).ToArray(),
            second.Select(SerializeArtifact).ToArray());
    }

    [TestMethod]
    public void Generate_matches_compiled_catalog_product_fixtures()
    {
        var artifacts = GenerateWithLayui(
            FullNetCrudSchemaTests.CreateProductSchema());
        var fixtureRoot = Path.Combine(
            FindRepositoryRoot(),
            "tests",
            "Full.NET.UnitTests",
            "CodeGeneration",
            "Fixtures",
            "CatalogProduct");

        foreach (var artifact in artifacts)
        {
            var fixturePath = Path.Combine(
                fixtureRoot,
                artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.IsTrue(
                File.Exists(fixturePath),
                $"缺少代码生成固定夹具：{artifact.RelativePath}");
            Assert.AreEqual(
                NormalizeFixtureContent(artifact.Content),
                NormalizeFixtureContent(File.ReadAllText(fixturePath)),
                $"代码生成固定夹具漂移：{artifact.RelativePath}");
        }
    }

    private static string NormalizeFixtureContent(string content) =>
        string.Join(
            '\n',
            content.ReplaceLineEndings("\n")
                .Split('\n')
                .Select(line => line.TrimEnd()));

    private static string Artifact(
        IEnumerable<GeneratedArtifact> artifacts,
        string relativePath) =>
        artifacts.Single(artifact => artifact.RelativePath == relativePath).Content;

    private static FullNetCrudSchema CreateExplicitScopeSchema(
        FullNetCrudDataScope dataScope)
    {
        var source = FullNetCrudSchemaTests.CreateProductSchema();
        return FullNetCrudSchema.CreateProject(
            source.OwnerKey,
            source.ModuleKey,
            source.EntityKey,
            source.DatabaseTableName,
            source.RootNamespace,
            source.ClrTypeName,
            source.ApiResourceName,
            source.PermissionResourceName,
            dataScope,
            source.HasVersion,
            source.Columns
                .Where(column => column.DatabaseName != "TenantId")
                .ToArray());
    }

    private static IReadOnlyList<FullNetColumn> CapabilityColumns() =>
    [
        .. FullNetCrudSchemaTests.CreateProductSchema().Columns,
        new(
            "CreatedById",
            "CreatedById",
            "createdById",
            FullNetScalarType.Uuid),
        new(
            "UpdatedAtUtc",
            "UpdatedAtUtc",
            "updatedAtUtc",
            FullNetScalarType.DateTimeUtc,
            IsNullable: true),
        new(
            "UpdatedById",
            "UpdatedById",
            "updatedById",
            FullNetScalarType.Uuid,
            IsNullable: true),
        new(
            "IsDeleted",
            "IsDeleted",
            "isDeleted",
            FullNetScalarType.Boolean),
        new(
            "DeletedAtUtc",
            "DeletedAtUtc",
            "deletedAtUtc",
            FullNetScalarType.DateTimeUtc,
            IsNullable: true),
        new(
            "DeletedById",
            "DeletedById",
            "deletedById",
            FullNetScalarType.Uuid,
            IsNullable: true),
        new(
            "OrganizationUnitId",
            "OrganizationUnitId",
            "organizationUnitId",
            FullNetScalarType.Uuid),
    ];

    private static FullNetCrudSchema CreateExplicitLifecycleSchema(
        FullNetCrudScene scene = FullNetCrudScene.Single,
        IReadOnlyList<FullNetCrudRelationship>? relationships = null,
        FullNetCrudOwnershipMode ownershipMode = FullNetCrudOwnershipMode.None)
    {
        var columns = new List<FullNetColumn>
        {
            new("Id", "Id", "id", FullNetScalarType.Uuid),
            new("TenantId", "TenantId", "tenantId", FullNetScalarType.Uuid),
            new(
                "Name",
                "Name",
                "displayName",
                FullNetScalarType.String,
                MaxLength: 200),
            new("Version", "Version", "version", FullNetScalarType.Int64),
            new(
                "CreatedAtUtc",
                "CreatedAtUtc",
                "createdAtUtc",
                FullNetScalarType.DateTimeUtc),
            new(
                "CreatedById",
                "CreatedById",
                "createdById",
                FullNetScalarType.Uuid),
            new(
                "UpdatedAtUtc",
                "UpdatedAtUtc",
                "updatedAtUtc",
                FullNetScalarType.DateTimeUtc,
                IsNullable: true),
            new(
                "UpdatedById",
                "UpdatedById",
                "updatedById",
                FullNetScalarType.Uuid,
                IsNullable: true),
            new(
                "IsDeleted",
                "IsDeleted",
                "isDeleted",
                FullNetScalarType.Boolean),
            new(
                "DeletedAtUtc",
                "DeletedAtUtc",
                "deletedAtUtc",
                FullNetScalarType.DateTimeUtc,
                IsNullable: true),
            new(
                "DeletedById",
                "DeletedById",
                "deletedById",
                FullNetScalarType.Uuid,
                IsNullable: true),
        };
        if (ownershipMode == FullNetCrudOwnershipMode.OrganizationUnit)
        {
            columns.Add(new(
                "OrganizationUnitId",
                "OrganizationUnitId",
                "organizationUnitId",
                FullNetScalarType.Uuid));
        }

        if (scene == FullNetCrudScene.Tree)
        {
            columns.Add(new(
                "ParentId",
                "ParentId",
                "parentId",
                FullNetScalarType.Uuid,
                IsNullable: true));
        }

        return FullNetCrudSchema.CreateProject(
            ownerKey: "acme",
            moduleKey: "catalog",
            entityKey: "product",
            databaseTableName: "acme_catalog_product",
            rootNamespace: "Acme.Modules.Catalog",
            clrTypeName: "Product",
            apiResourceName: "products",
            permissionResourceName: "products",
            FullNetCrudDataScope.TenantRequired,
            new FullNetCrudEntityCapabilities(
                FullNetCrudDeleteMode.SoftDelete,
                HasCreatedAudit: true,
                HasUpdatedAudit: true,
                HasDeletedAudit: true,
                HasVersion: true,
                ownershipMode),
            scene,
            relationships ?? [],
            columns);
    }

    private static FullNetCrudSchema CreateImmutableSchema() =>
        FullNetCrudSchema.CreateProject(
            ownerKey: "acme",
            moduleKey: "catalog",
            entityKey: "product",
            databaseTableName: "acme_catalog_product",
            rootNamespace: "Acme.Modules.Catalog",
            clrTypeName: "Product",
            apiResourceName: "products",
            permissionResourceName: "products",
            FullNetCrudDataScope.TenantRequired,
            new FullNetCrudEntityCapabilities(
                FullNetCrudDeleteMode.Immutable,
                HasCreatedAudit: true,
                HasUpdatedAudit: false,
                HasDeletedAudit: false,
                HasVersion: false,
                FullNetCrudOwnershipMode.None),
            FullNetCrudScene.Single,
            [],
            [
                new("Id", "Id", "id", FullNetScalarType.Uuid),
                new(
                    "TenantId",
                    "TenantId",
                    "tenantId",
                    FullNetScalarType.Uuid),
                new(
                    "Name",
                    "Name",
                    "displayName",
                    FullNetScalarType.String,
                    MaxLength: 200),
                new(
                    "CreatedAtUtc",
                    "CreatedAtUtc",
                    "createdAtUtc",
                    FullNetScalarType.DateTimeUtc),
                new(
                    "CreatedById",
                    "CreatedById",
                    "createdById",
                    FullNetScalarType.Uuid),
            ]);

    private static FullNetCrudSchema CreateTreeSchema() =>
        CreateHardDeleteSchema(FullNetCrudScene.Tree);

    private static FullNetCrudSchema CreateHardDeleteSchema(
        FullNetCrudScene scene = FullNetCrudScene.Single) =>
        FullNetCrudSchema.CreateProject(
            ownerKey: "acme",
            moduleKey: "catalog",
            entityKey: "product",
            databaseTableName: "acme_catalog_product",
            rootNamespace: "Acme.Modules.Catalog",
            clrTypeName: "Product",
            apiResourceName: "products",
            permissionResourceName: "products",
            FullNetCrudDataScope.TenantRequired,
            new FullNetCrudEntityCapabilities(
                FullNetCrudDeleteMode.HardDelete,
                HasCreatedAudit: false,
                HasUpdatedAudit: false,
                HasDeletedAudit: false,
                HasVersion: true,
                FullNetCrudOwnershipMode.None),
            scene,
            [],
            new FullNetColumn[]
            {
                new("Id", "Id", "id", FullNetScalarType.Uuid),
                new(
                    "TenantId",
                    "TenantId",
                    "tenantId",
                    FullNetScalarType.Uuid),
            }
            .Concat(scene == FullNetCrudScene.Tree
                ?
                [
                    new FullNetColumn(
                        "ParentId",
                        "ParentId",
                        "parentId",
                        FullNetScalarType.Uuid,
                        IsNullable: true),
                ]
                : [])
            .Concat(
            [
                new(
                    "Name",
                    "Name",
                    "displayName",
                    FullNetScalarType.String,
                    MaxLength: 200),
                new("Version", "Version", "version", FullNetScalarType.Int64),
            ])
            .ToArray());

    private static string SerializeArtifact(GeneratedArtifact artifact) =>
        $"{artifact.Kind}\n{artifact.RelativePath}\n{artifact.Content}";

    private static T ReadParameter<T>(object parameters, string name)
    {
        Assert.IsInstanceOfType<IReadOnlyDictionary<string, object?>>(parameters);
        return (T)((IReadOnlyDictionary<string, object?>)parameters)[name]!;
    }

    private static string FindRepositoryRoot()
        => Full.NET.Tests.CodeGeneration.CodeGenerationRemediationSchemas.RepositoryRoot();

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _previousUiCulture = CultureInfo.CurrentUICulture;

        public CultureScope(string culture)
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _previousCulture;
            CultureInfo.CurrentUICulture = _previousUiCulture;
        }
    }

    private sealed class RecordingMultiResultQueryExecutor(
        long total,
        ProductRecord row) : IMultiResultQueryExecutor
    {
        public int CallCount { get; private set; }

        public SqlStatement? Statement { get; private set; }

        public object? Parameters { get; private set; }

        public Task<TResult> QueryMultipleAsync<TResult>(
            SqlStatement statement,
            object? parameters,
            Func<IMultiResultReader, CancellationToken, Task<TResult>> projector,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            Statement = statement;
            Parameters = parameters;
            return projector(
                new ScriptedMultiResultReader(total, row),
                cancellationToken);
        }
    }

    private sealed class ScriptedMultiResultReader(
        long total,
        ProductRecord row) : IMultiResultReader
    {
        public Task<T?> ReadSingleOrDefaultAsync<T>() =>
            Task.FromResult((T?)(object)total);

        public Task<IReadOnlyList<T>> ReadAsync<T>() =>
            Task.FromResult<IReadOnlyList<T>>([(T)(object)row]);
    }

    private sealed class RejectingQueryExecutor : IQueryExecutor
    {
        public static RejectingQueryExecutor Instance { get; } = new();

        public Task<T?> QuerySingleOrDefaultAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(
                "分页列表不得发起额外的普通单结果查询。");

        public Task<IReadOnlyList<T>> QueryAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(
                "分页列表不得发起额外的普通列表查询。");
    }
}
