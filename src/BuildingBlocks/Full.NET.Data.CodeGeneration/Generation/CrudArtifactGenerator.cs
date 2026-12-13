using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Full.NET.Data.CodeGeneration.Schema;

namespace Full.NET.Data.CodeGeneration.Generation;

/// <summary>
/// 从已经确认名称的 CRUD Schema 生成首批跨栈契约、SQL 与客户端 API 产物。
/// </summary>
public static class CrudArtifactGenerator
{
    /// <summary>冻结到预览与下载摘要的内置模板版本，模板行为变化时显式演进。</summary>
    public const string GeneratorVersion = "2026.12.12.2";
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>
    /// 生成不依赖当前时间、文化、机器路径或随机数的内存产物清单。
    /// </summary>
    /// <param name="schema">已经通过 Naming Profile 与 CRUD 不变量校验的输入。</param>
    /// <param name="includeLayuiClientArtifacts">是否生成 Layui 客户端产物；默认 false（Frozen 客户端仅授权维护时启用）。</param>
    /// <returns>按相对路径稳定排序且路径唯一的只读产物集合。</returns>
    /// <remarks>
    /// 产物生成顺序与不变量：Contracts 与 SQL 始终生成；Layui 客户端仅在显式启用时生成；Vue/OpenAPI/授权片段/报告无条件生成；Endpoint/Feature/Record 与迁移模板仅在 DataScope 非 Unspecified 时生成。
    /// 所有产物路径依赖 Naming Profile 产出的稳定名称，跨机器、跨进程必须字节级一致，禁止引入时间、随机数或机器路径。
    /// </remarks>
    public static IReadOnlyList<GeneratedArtifact> Generate(
        FullNetCrudSchema schema,
        bool includeLayuiClientArtifacts = false)
    {
        ArgumentNullException.ThrowIfNull(schema);
        EnsureSupportedExplicitCapabilities(schema);
        _ = CrudUniqueKeyGenerator.Keys(schema);

        var artifacts = new List<GeneratedArtifact>
        {
            new GeneratedArtifact(
                $"backend/{schema.ClrTypeName}Contracts.g.cs",
                GeneratedArtifactKind.Backend,
                (GenerateContracts(schema) + "\n" + CrudListQueryGenerator.Contracts(schema) + "\n" + CrudAggregateGenerator.Contracts(schema) + "\n" + CrudRelationshipLookupGenerator.Contracts(schema)).TrimEnd() + "\n"),
            new GeneratedArtifact(
                $"backend/{schema.ClrTypeName}Sql.g.cs",
                GeneratedArtifactKind.Backend,
                GenerateSql(schema)),
        };
        if (includeLayuiClientArtifacts)
        {
            artifacts.Add(new GeneratedArtifact(
                $"clients/layui/{schema.ApiResourceName}-page.generated.js",
                GeneratedArtifactKind.LayuiClient,
                CrudClientPageModelGenerator.GenerateLayui(schema)));
            artifacts.Add(new GeneratedArtifact(
                $"clients/layui/{schema.ApiResourceName}.generated.js",
                GeneratedArtifactKind.LayuiClient,
                GenerateLayuiClient(schema)));
        }

        artifacts.AddRange(
        [
            new GeneratedArtifact(
                $"clients/vue/{schema.ApiResourceName}-page.generated.ts",
                GeneratedArtifactKind.VueClient,
                CrudClientPageModelGenerator.GenerateVue(schema)),
            new GeneratedArtifact(
                $"clients/vue/{schema.ApiResourceName}.generated.ts",
                GeneratedArtifactKind.VueClient,
                GenerateVueClient(schema)),
            new GeneratedArtifact(
                $"clients/vue/{schema.ApiResourceName}View.vue",
                GeneratedArtifactKind.VueView,
                CrudVueViewGenerator.Generate(schema)),
            new GeneratedArtifact(
                $"contracts/openapi/{schema.ApiResourceName}.generated.openapi.json",
                GeneratedArtifactKind.OpenApiContract,
                CrudOpenApiContractGenerator.Generate(schema)),
            new GeneratedArtifact(
                $"backend/{schema.ClrTypeName}AuthorizationContributor.fragment.cs",
                GeneratedArtifactKind.Backend,
                CrudAuthorizationContributorFragmentGenerator.Generate(schema)),
            new GeneratedArtifact(
                $"reports/{schema.ApiResourceName}.generation.json",
                GeneratedArtifactKind.Report,
                GenerateReport(schema)),
        ]);
        if (schema.DataScope != FullNetCrudDataScope.Unspecified)
        {
            artifacts.Add(new GeneratedArtifact(
                $"backend/{schema.ClrTypeName}Endpoint.g.cs",
                GeneratedArtifactKind.Backend,
                CrudBackendFeatureGenerator.GenerateEndpoint(schema)));
            artifacts.Add(new GeneratedArtifact(
                $"backend/{schema.ClrTypeName}Feature.g.cs",
                GeneratedArtifactKind.Backend,
                CrudBackendFeatureGenerator.GenerateFeature(schema)));
            artifacts.Add(new GeneratedArtifact(
                $"backend/{schema.ClrTypeName}Record.g.cs",
                GeneratedArtifactKind.Backend,
                CrudBackendFeatureGenerator.GenerateRecord(schema)));
            artifacts.Add(new GeneratedArtifact(
                $"templates/migrations/MySql/Create{schema.ClrTypeName}.sql.template",
                GeneratedArtifactKind.MigrationTemplate,
                CrudMigrationTemplateGenerator.GenerateMySql(schema)));
            foreach (var provider in new[] { DatabaseMetadataProvider.PostgreSql, DatabaseMetadataProvider.Oracle })
            {
                artifacts.Add(new GeneratedArtifact(
                    $"templates/migrations/{provider}/Create{schema.ClrTypeName}.sql.template",
                    GeneratedArtifactKind.MigrationTemplate,
                    CrudMigrationTemplateGenerator.GenerateAdditional(schema, provider)));
            }
            artifacts.Add(new GeneratedArtifact(
                $"templates/migrations/SqlServer/Create{schema.ClrTypeName}.sql.template",
                GeneratedArtifactKind.MigrationTemplate,
                CrudMigrationTemplateGenerator.GenerateSqlServer(schema)));
            artifacts.Add(new GeneratedArtifact(
                $"templates/tests/{schema.ClrTypeName}MigrationIntegrationTests.cs.template",
                GeneratedArtifactKind.IntegrationTestTemplate,
                CrudMigrationTemplateGenerator.GenerateIntegrationTest(schema)));
        }

        artifacts.AddRange(CrudAggregateGenerator.Artifacts(schema));
        artifacts.AddRange(CrudRelationshipLookupGenerator.Artifacts(schema));
        // 不同平台的原始字符串与 AppendLine 可能混用换行符，摘要和落盘共用最终 LF 文本。
        return Array.AsReadOnly(artifacts
            .Select(artifact => artifact with { Content = Normalize(artifact.Content) })
            .OrderBy(artifact => artifact.RelativePath, StringComparer.Ordinal)
            .ToArray());
    }

    private static string GenerateContracts(FullNetCrudSchema schema)
    {
        if (!schema.UsesLegacyEntityCapabilities)
        {
            return GenerateExplicitContracts(schema);
        }

        var responseParameters = RenderCSharpParameters(schema.Columns);
        var mutableColumns = MutableColumns(schema).ToArray();
        var createParameters = RenderCSharpParameters(mutableColumns);
        var updateColumns = schema.HasVersion
            ? mutableColumns.Concat([RequiredColumn(schema, "Version")])
            : mutableColumns;
        var updateParameters = RenderCSharpParameters(updateColumns);
        var disableContract = schema.HasVersion
            ? $"""


            public sealed record Disable{schema.ClrTypeName}Request(
            {RenderCSharpParameters([RequiredColumn(schema, "Version")])});
            """
            : string.Empty;
        var errorCodes = CrudBackendFeatureGenerator.GenerateErrorCodes(schema);

        return Normalize(
            $$""""
            #nullable enable

            using System;
            using System.Text.Json.Serialization;

            namespace {{schema.RootNamespace}}.Generated;

            public static class {{schema.ClrTypeName}}Permissions
            {
                /// <summary>允许读取实体列表与详情。</summary>
                public const string Read = "{{schema.ReadPermission}}";
                /// <summary>允许创建、更新与停用实体。</summary>
                public const string Write = "{{schema.WritePermission}}";
            }

            public sealed record {{schema.ClrTypeName}}Response(
            {{responseParameters}});

            public sealed record Create{{schema.ClrTypeName}}Request(
            {{createParameters}});

            public sealed record Update{{schema.ClrTypeName}}Request(
            {{updateParameters}});{{disableContract}}{{errorCodes}}
            """");
    }

    private static string GenerateSql(FullNetCrudSchema schema)
    {
        if (!schema.UsesLegacyEntityCapabilities)
        {
            return GenerateExplicitSql(schema);
        }

        var projection = string.Join(
            ",\n            ",
            schema.Columns.Select(column => column.DatabaseName == column.ClrPropertyName
                ? column.DatabaseName : $"{column.DatabaseName} AS {column.ClrPropertyName}"));
        var tenantFilter = schema.IsTenantScoped
            ? "\n            AND TenantId = @TenantId"
            : string.Empty;
        var countTenantFilter = schema.IsTenantScoped
            ? "\n        WHERE TenantId = @TenantId"
            : string.Empty;
        var insertColumns = string.Join(
            ", ",
            schema.Columns.Select(column => column.DatabaseName));
        var insertParameters = string.Join(
            ", ",
            schema.Columns.Select(column => $"@{column.DatabaseName}"));
        var mutableColumns = MutableColumns(schema).ToArray();
        if (mutableColumns.Length == 0)
        {
            throw new ArgumentException(
                "CRUD Schema 至少需要一个可更新字段。",
                nameof(schema));
        }

        var updateAssignments = string.Join(
            ",\n            ",
            mutableColumns.Select(column =>
                $"{column.DatabaseName} = @{column.DatabaseName}")
                .Concat(schema.HasVersion ? ["Version = Version + 1"] : []));
        var versionFilter = schema.HasVersion
            ? "\n            AND Version = @Version"
            : string.Empty;
        var disableAssignment = schema.HasVersion
            ? "IsActive = 0,\n            Version = Version + 1"
            : "IsActive = 0";
        var dataUsing = schema.DataScope != FullNetCrudDataScope.Unspecified
            ? "using Full.NET.Data.Abstractions;\n\n"
            : string.Empty;
        var tenantStatements =
            CrudListQueryGenerator.Sql(schema, projection) + CrudBackendFeatureGenerator.GenerateSqlStatementMembers(schema);

        return Normalize(
            $$""""
            {{dataUsing}}namespace {{schema.RootNamespace}}.Generated;

            public static class {{schema.ClrTypeName}}Sql
            {
                /// <summary>按主键查询单条实体，含租户过滤。</summary>
                public const string FindById = """
                    SELECT
                        {{projection}}
                    FROM {{schema.DatabaseTableName}}
                    WHERE Id = @Id{{tenantFilter}};
                    """;

                /// <summary>统计实体总数，含租户过滤。</summary>
                public const string Count = """
                    SELECT COUNT(1)
                    FROM {{schema.DatabaseTableName}}{{countTenantFilter}};
                    """;

                /// <summary>SQL Server 分页列表查询，按 Id 升序，含租户过滤。</summary>
                public const string ListSqlServer = """
                    SELECT
                        {{projection}}
                    FROM {{schema.DatabaseTableName}}
                    WHERE 1 = 1{{tenantFilter}}
                    ORDER BY Id
                    OFFSET @Offset ROWS
                    FETCH NEXT @PageSize ROWS ONLY;
                    """;

                /// <summary>MySQL 分页列表查询，按 Id 升序，含租户过滤。</summary>
                public const string ListMySql = """
                    SELECT
                        {{projection}}
                    FROM {{schema.DatabaseTableName}}
                    WHERE 1 = 1{{tenantFilter}}
                    ORDER BY Id
                    LIMIT @PageSize OFFSET @Offset;
                    """;

                /// <summary>插入实体记录。</summary>
                public const string Insert = """
                    INSERT INTO {{schema.DatabaseTableName}} (
                        {{insertColumns}})
                    VALUES (
                        {{insertParameters}});
                    """;

                /// <summary>更新实体字段，含租户与乐观锁版本校验。</summary>
                public const string Update = """
                    UPDATE {{schema.DatabaseTableName}}
                    SET {{updateAssignments}}
                    WHERE Id = @Id{{tenantFilter}}{{versionFilter}};
                    """;

                /// <summary>停用实体（置 IsActive=0），含租户与版本校验。</summary>
                public const string Disable = """
                    UPDATE {{schema.DatabaseTableName}}
                    SET {{disableAssignment}}
                    WHERE Id = @Id{{tenantFilter}}{{versionFilter}};
                    """;{{tenantStatements}}
            }
            """");
    }

    private static string GenerateVueClient(FullNetCrudSchema schema) =>
        GenerateOpenApiVueClient(schema);

    /// <summary>生成消费应用自有 OpenAPI 客户端的 Vue 薄适配器，不改写共享包入口。</summary>
    /// <param name="schema">已确认的业务 Schema，用于操作命名和页面能力。</param>
    /// <param name="clientModuleSpecifier">从适配器位置解析的静态业务客户端模块，须导出所需操作和模型。</param>
    /// <returns>沿用共享 HTTP 运行时、从指定模块读取业务契约的适配器源码。</returns>
    public static string GenerateVueClient(FullNetCrudSchema schema, string clientModuleSpecifier)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return GenerateOpenApiVueClient(schema, TypeScriptModuleSpecifier.Validate(clientModuleSpecifier));
    }

    private static string GenerateOpenApiVueClient(FullNetCrudSchema schema, string? clientModuleSpecifier = null)
    {
        var entity = schema.ClrTypeName;
        var resource = HttpSegmentToPascalCase(schema.ApiResourceName);
        var operationPrefix = LowerFirst(HttpSegmentToPascalCase(schema.ModuleKey));
        var apiFactoryName = HttpSegmentToPascalCase(schema.ApiResourceName);
        var action = schema.UsesLegacyEntityCapabilities ? "Disable" : "Delete";
        var actionMember = schema.UsesLegacyEntityCapabilities ? "disable" : "delete";
        var operationImports = new List<string>
        {
            $"{operationPrefix}Create{entity}{(CrudAggregateGenerator.Enabled(schema) ? "Aggregate" : string.Empty)}",
            $"{operationPrefix}List{resource}",
        };
        var typeImports = new List<string>
        {
            $"Create{entity}Request",
            "HttpClient",
            $"{entity}Response",
        };
        if (CrudAggregateGenerator.Enabled(schema))
        {
            operationImports.Add($"{operationPrefix}Get{entity}Aggregate");
            typeImports.AddRange([$"{entity}DetailInput", $"{entity}DetailEdit", $"{entity}DetailRemoval", $"{entity}DetailResponse", $"{entity}AggregateResponse"]);
        }
        if (CrudRelationshipLookupGenerator.Enabled(schema))
        {
            operationImports.AddRange([$"{operationPrefix}List{entity}SourceOptions", $"{operationPrefix}List{entity}TargetOptions"]);
            typeImports.Add($"{entity}RelationOption");
        }
        if (schema.EntityCapabilities.CanUpdate)
        {
            operationImports.Add($"{operationPrefix}Update{entity}{(CrudAggregateGenerator.Enabled(schema) ? "Aggregate" : string.Empty)}");
            typeImports.Add($"Update{entity}Request");
        }
        if (schema.EntityCapabilities.CanDelete)
        {
            operationImports.Add($"{operationPrefix}{action}{entity}");
            if (schema.HasVersion)
            {
                typeImports.Add($"{action}{entity}Request");
            }
        }

        var imports = string.Join(",\n", operationImports
            .OrderBy(value => value, StringComparer.Ordinal)
            .Select(value => $"  {value}")
            .Concat(typeImports.Where(value => clientModuleSpecifier is null || value != "HttpClient")
                .OrderBy(value => value, StringComparer.Ordinal)
                .Select(value => $"  type {value}")));
        var exportedTypes = string.Join(",\n", typeImports
            .Where(value => value != "HttpClient")
            .OrderBy(value => value, StringComparer.Ordinal)
            .Select(value => $"  type {value}"));
        var updateMember = schema.EntityCapabilities.CanUpdate
            ? $$"""
            update: (id: string, input: Update{{entity}}Request{{(CrudAggregateGenerator.Enabled(schema) ? $", changes: {entity}DetailChanges" : string.Empty)}}, signal?: AbortSignal) =>
              {{operationPrefix}}Update{{entity}}{{(CrudAggregateGenerator.Enabled(schema) ? "Aggregate" : string.Empty)}}(
                http,
                { {{LowerFirst(entity)}}Id: id, body: {{(CrudAggregateGenerator.Enabled(schema) ? "{ master: input, added: [...changes.added], updated: [...changes.updated], removed: [...changes.removed] }" : "input")}} }, signal
              )
            """
            : string.Empty;
        var actionInputType = schema.HasVersion
            ? $", input: {action}{entity}Request"
            : string.Empty;
        var actionBody = schema.HasVersion ? ", body: input" : string.Empty;
        var deleteMember = schema.EntityCapabilities.CanDelete
            ? $$"""
            {{actionMember}}: (id: string{{actionInputType}}, signal?: AbortSignal) =>
              {{operationPrefix}}{{action}}{{entity}}(
                http,
                { {{LowerFirst(entity)}}Id: id{{actionBody}} }, signal
              )
            """
            : string.Empty;
        var aggregateRead = CrudAggregateGenerator.Enabled(schema) ? $"getAggregate: (id: string) => {operationPrefix}Get{entity}Aggregate(http, {{ {LowerFirst(entity)}Id: id }})" : string.Empty;
        var lookupMembers = CrudRelationshipLookupGenerator.Enabled(schema) ? string.Join(",\n", Enumerable.Range(0, 2).Select(index =>
            $"{CrudRelationshipLookupGenerator.Segment(index)}Options: (search = '', page = 1, selected?: string{(CrudOrganizationOwnershipGenerator.IsOrganizationUnitOwned(schema) ? ", organizationUnitId?: string" : string.Empty)}) => {operationPrefix}List{entity}{CrudRelationshipLookupGenerator.Side(index)}Options(http, {{ search, page, pageSize: 20, selected{(CrudOrganizationOwnershipGenerator.IsOrganizationUnitOwned(schema) ? ", organizationUnitId" : string.Empty)} }})")) : string.Empty;
        var additionalMembers = new[] { updateMember, deleteMember, aggregateRead, lookupMembers }
            .Where(value => value.Length > 0)
            .ToArray();
        var renderedAdditionalMembers = additionalMembers.Length == 0
            ? string.Empty
            : ",\n" + IndentLines(string.Join(",\n", additionalMembers), 4);
        var permissionMembers = schema.UsesLegacyEntityCapabilities
            ? $$"""
              read: '{{schema.ReadPermission}}',
              write: '{{schema.WritePermission}}'
            """
            : $$"""
              read: '{{schema.ReadPermission}}',
              create: '{{schema.CreatePermission}}',
              update: '{{schema.UpdatePermission}}',
              disable: '{{schema.DisablePermission}}',
              write: '{{schema.WritePermission}}'
            """;

        var clientModule = clientModuleSpecifier ?? "@fullnet/client-contracts";
        var runtimeImport = clientModuleSpecifier is null ? string.Empty
            : "import type { HttpClient } from '@fullnet/client-contracts';\n";
        return runtimeImport + Normalize(
            $$"""
            import {
            {{imports}}
            } from '{{clientModule}}';

            export {
            {{exportedTypes}}
            } from '{{clientModule}}';

            export type GeneratedRequest = HttpClient;

            {{CrudListQueryGenerator.ClientOptions(schema)}}
            {{(CrudAggregateGenerator.Enabled(schema) ? $"export interface {entity}DetailChanges {{ added: readonly {entity}DetailInput[]; updated: readonly {entity}DetailEdit[]; removed: readonly {entity}DetailRemoval[] }}" : string.Empty)}}

            export const {{LowerFirst(entity)}}Permissions = {
            {{permissionMembers}}
            } as const;

            export function create{{apiFactoryName}}Api(
              http: GeneratedRequest
            ) {
              return {
                list: (page = 1, pageSize = 20, query: {{entity}}ListOptions = {}, signal?: AbortSignal) =>
                  {{operationPrefix}}List{{resource}}(http, { page, pageSize, ...query }, signal),
                create: (input: Create{{entity}}Request{{(CrudAggregateGenerator.Enabled(schema) ? $", details: readonly {entity}DetailInput[]" : string.Empty)}}{{(CrudOrganizationOwnershipGenerator.IsOrganizationUnitOwned(schema) ? ", organizationUnitId: string" : string.Empty)}}, signal?: AbortSignal) =>
                  {{operationPrefix}}Create{{entity}}{{(CrudAggregateGenerator.Enabled(schema) ? "Aggregate" : string.Empty)}}(http, { body: {{(CrudAggregateGenerator.Enabled(schema) ? "{ master: input, details: [...details] }" : "input")}}{{(CrudOrganizationOwnershipGenerator.IsOrganizationUnitOwned(schema) ? ", 'X-FullNet-Organization-Unit-Id': organizationUnitId" : string.Empty)}} }, signal){{renderedAdditionalMembers}}
              };
            }
            """);
    }

    private static string GenerateLegacyVueClient(FullNetCrudSchema schema)
    {
        if (!schema.UsesLegacyEntityCapabilities)
        {
            return GenerateExplicitVueClient(schema);
        }

        var responseProperties = RenderTypeScriptProperties(schema.Columns);
        var mutableColumns = MutableColumns(schema).ToArray();
        var createProperties = RenderTypeScriptProperties(mutableColumns);
        var updateColumns = schema.HasVersion
            ? mutableColumns.Concat([RequiredColumn(schema, "Version")])
            : mutableColumns;
        var updateProperties = RenderTypeScriptProperties(updateColumns);
        var disableInterface = schema.HasVersion
            ? $$"""


            export interface Disable{{schema.ClrTypeName}}Request {
            {{RenderTypeScriptProperties([RequiredColumn(schema, "Version")])}}
            }
            """
            : string.Empty;
        var disableMember = IndentLines(
            schema.HasVersion
                ? $$"""
                disable: (id: string, input: Disable{{schema.ClrTypeName}}Request) =>
                  request<{{schema.ClrTypeName}}Response>(
                    `${basePath}/${encodeURIComponent(id)}/disable`,
                    jsonRequest('POST', input)
                  )
                """
                : $$"""
                disable: (id: string) =>
                  request<{{schema.ClrTypeName}}Response>(
                    `${basePath}/${encodeURIComponent(id)}/disable`,
                    { method: 'POST' }
                  )
                """,
            4);
        var apiPath = $"/api/v1/{schema.ModuleKey}/{schema.ApiResourceName}";
        var apiFactoryName = HttpSegmentToPascalCase(schema.ApiResourceName);

        return Normalize(
            $$"""
            export interface {{schema.ClrTypeName}}Response {
            {{responseProperties}}
            }

            export interface Create{{schema.ClrTypeName}}Request {
            {{createProperties}}
            }

            export interface Update{{schema.ClrTypeName}}Request {
            {{updateProperties}}
            }{{disableInterface}}

            export interface GeneratedPage<T> {
              items: T[];
              page: number;
              pageSize: number;
              total: number;
            }

            export type GeneratedRequest = <T>(
              path: string,
              init?: RequestInit
            ) => Promise<T>;

            export const {{LowerFirst(schema.ClrTypeName)}}Permissions = {
              read: '{{schema.ReadPermission}}',
              write: '{{schema.WritePermission}}'
            } as const;

            export function create{{apiFactoryName}}Api(
              request: GeneratedRequest
            ) {
              const basePath = '{{apiPath}}';
              return {
                list: (page = 1, pageSize = 20) =>
                  request<GeneratedPage<{{schema.ClrTypeName}}Response>>(
                    `${basePath}?page=${page}&pageSize=${pageSize}`
                  ),
                create: (input: Create{{schema.ClrTypeName}}Request) =>
                  request<{{schema.ClrTypeName}}Response>(basePath, jsonRequest('POST', input)),
                update: (id: string, input: Update{{schema.ClrTypeName}}Request) =>
                  request<{{schema.ClrTypeName}}Response>(
                    `${basePath}/${encodeURIComponent(id)}`,
                    jsonRequest('PUT', input)
                  ),
            {{disableMember}}
              };
            }

            function jsonRequest(method: 'POST' | 'PUT', body: unknown): RequestInit {
              return {
                method,
                headers: { 'content-type': 'application/json' },
                body: JSON.stringify(body)
              };
            }
            """);
    }

    private static string GenerateLayuiClient(FullNetCrudSchema schema)
    {
        if (!schema.UsesLegacyEntityCapabilities)
        {
            return GenerateExplicitLayuiClient(schema);
        }

        var apiPath = $"/api/v1/{schema.ModuleKey}/{schema.ApiResourceName}";
        var apiFactoryName = HttpSegmentToPascalCase(schema.ApiResourceName);
        var disableMember = IndentLines(
            schema.HasVersion
                ? """
                disable(id, input) {
                  return request(
                    `${basePath}/${encodeURIComponent(id)}/disable`,
                    jsonRequest('POST', input)
                  );
                }
                """
                : """
                disable(id) {
                  return request(
                    `${basePath}/${encodeURIComponent(id)}/disable`,
                    { method: 'POST' }
                  );
                }
                """,
            4);
        return Normalize(
            $$"""
            export const {{LowerFirst(schema.ClrTypeName)}}Permissions = Object.freeze({
              read: '{{schema.ReadPermission}}',
              write: '{{schema.WritePermission}}'
            });

            export function create{{apiFactoryName}}Api(request) {
              const basePath = '{{apiPath}}';
              return Object.freeze({
                list(page = 1, pageSize = 20) {
                  return request(`${basePath}?page=${page}&pageSize=${pageSize}`);
                },
                create(input) {
                  return request(basePath, jsonRequest('POST', input));
                },
                update(id, input) {
                  return request(
                    `${basePath}/${encodeURIComponent(id)}`,
                    jsonRequest('PUT', input)
                  );
                },
            {{disableMember}}
              });
            }

            function jsonRequest(method, body) {
              return {
                method,
                headers: { 'content-type': 'application/json' },
                body: JSON.stringify(body)
              };
            }
            """);
    }

    private static string GenerateReport(FullNetCrudSchema schema)
    {
        var report = new JsonObject
        {
            ["generatorVersion"] = GeneratorVersion,
            ["ownerKey"] = schema.OwnerKey,
            ["moduleKey"] = schema.ModuleKey,
            ["entityKey"] = schema.EntityKey,
            ["databaseTableName"] = schema.DatabaseTableName,
            ["rootNamespace"] = schema.RootNamespace,
            ["clrTypeName"] = schema.ClrTypeName,
            ["apiResourceName"] = schema.ApiResourceName,
            ["permissionResourceName"] = schema.PermissionResourceName,
            ["readPermission"] = schema.ReadPermission,
            ["createPermission"] = schema.CreatePermission,
            ["updatePermission"] = schema.UpdatePermission,
            ["disablePermission"] = schema.DisablePermission,
            ["writePermission"] = schema.WritePermission,
            ["isTenantScoped"] = schema.IsTenantScoped,
            ["dataScope"] = FullNetCrudWireValues.ToWireValue(schema.DataScope),
            ["hasVersion"] = schema.HasVersion,
            ["usesLegacyEntityCapabilities"] = schema.UsesLegacyEntityCapabilities,
            ["legacyLifecycle"] = schema.UsesLegacyEntityCapabilities
                ? "disable"
                : null,
            ["scene"] = FullNetCrudWireValues.ToWireValue(schema.Scene),
        };
        var relationships = new JsonArray(
            schema.Relationships
                .Select(relationship => (JsonNode)new JsonObject
                {
                    ["principalEntityKey"] = relationship.PrincipalEntityKey,
                    ["principalColumnName"] = relationship.PrincipalColumnName,
                    ["principalDataScope"] = FullNetCrudWireValues.ToWireValue(
                        relationship.PrincipalDataScope),
                    ["dependentEntityKey"] = relationship.DependentEntityKey,
                    ["dependentColumnName"] = relationship.DependentColumnName,
                    ["dependentDataScope"] = FullNetCrudWireValues.ToWireValue(
                        relationship.DependentDataScope),
                    ["compositeKeyColumnNames"] = relationship.CompositeKeyColumnNames
                            is { Count: > 0 } compositeKeyColumnNames
                        ? new JsonArray(
                            compositeKeyColumnNames
                                .Select(name => (JsonNode)name)
                                .ToArray())
                        : null,
                    ["cascadeDelete"] = relationship.CascadeDelete,
                })
                .ToArray());
        report["relationships"] = relationships;
        if (schema.UsesLegacyEntityCapabilities)
        {
            report["entityCapabilities"] = null;
        }
        else
        {
            report["entityCapabilities"] = new JsonObject
            {
                ["deleteMode"] = FullNetCrudWireValues.ToWireValue(
                    schema.EntityCapabilities.DeleteMode),
                ["hasCreatedAudit"] = schema.EntityCapabilities.HasCreatedAudit,
                ["hasUpdatedAudit"] = schema.EntityCapabilities.HasUpdatedAudit,
                ["hasDeletedAudit"] = schema.EntityCapabilities.HasDeletedAudit,
                ["hasVersion"] = schema.EntityCapabilities.HasVersion,
                ["ownershipMode"] = FullNetCrudWireValues.ToWireValue(
                    schema.EntityCapabilities.OwnershipMode),
            };
            if (schema.EntityCapabilities.HasMutationPolicy)
                report["entityCapabilities"]!["hasMutationPolicy"] = true;
        }

        report["migrationTemplateGenerated"] =
            schema.DataScope != FullNetCrudDataScope.Unspecified;
        report["integrationTestTemplateGenerated"] =
            schema.DataScope != FullNetCrudDataScope.Unspecified;

        var columns = new JsonArray(
            schema.Columns
                .Select(column => (JsonNode)new JsonObject
                {
                    ["databaseName"] = column.DatabaseName,
                    ["clrPropertyName"] = column.ClrPropertyName,
                    ["jsonPropertyName"] = column.JsonPropertyName,
                    ["scalarType"] = FullNetCrudWireValues.ToWireValue(
                        column.ScalarType),
                    ["isNullable"] = column.IsNullable,
                    ["maxLength"] = column.MaxLength,
                    ["numericPrecision"] = column.NumericPrecision,
                    ["numericScale"] = column.NumericScale,
                })
                .ToArray());
        report["columns"] = columns;
        report["importExportGenerated"] = false;
        report["diagnostics"] = new JsonArray(schema.Columns.Where(column => column.Ui?.IncludeInImportExport == true).Select(column => (JsonNode)new JsonObject
        { ["code"] = "codegen.import_export_not_generated", ["level"] = "warning", ["column"] = column.DatabaseName }).ToArray());

        return Normalize(report.ToJsonString(ReportJsonOptions));
    }

    private static string GenerateExplicitContracts(FullNetCrudSchema schema)
    {
        var responseParameters = RenderCSharpParameters(schema.Columns);
        var writableColumns = WritableColumns(schema).ToArray();
        var createParameters = RenderCSharpParameters(writableColumns);
        var updateContract = schema.EntityCapabilities.CanUpdate
            ? $$"""


            public sealed record Update{{schema.ClrTypeName}}Request(
            {{RenderCSharpParameters(
                writableColumns.Concat(
                    schema.HasVersion
                        ? [RequiredColumn(schema, "Version")]
                        : []))}});
            """
            : string.Empty;
        var deleteContract = schema.EntityCapabilities.CanDelete
            && schema.HasVersion
            ? $$"""


            public sealed record Delete{{schema.ClrTypeName}}Request(
            {{RenderCSharpParameters([RequiredColumn(schema, "Version")])}});
            """
            : string.Empty;
        var errorCodes = CrudBackendFeatureGenerator.GenerateErrorCodes(schema);

        return Normalize(
            $$""""
            #nullable enable

            using System;
            using System.Text.Json.Serialization;

            namespace {{schema.RootNamespace}}.Generated;

            public static class {{schema.ClrTypeName}}Permissions
            {
                /// <summary>允许读取实体列表与详情。</summary>
                public const string Read = "{{schema.ReadPermission}}";
                /// <summary>允许创建实体。</summary>
                public const string Create = "{{schema.CreatePermission}}";
                /// <summary>允许更新实体。</summary>
                public const string Update = "{{schema.UpdatePermission}}";
                /// <summary>允许停用或删除实体。</summary>
                public const string Disable = "{{schema.DisablePermission}}";
            }

            public sealed record {{schema.ClrTypeName}}Response(
            {{responseParameters}});

            public sealed record Create{{schema.ClrTypeName}}Request(
            {{createParameters}});{{updateContract}}{{deleteContract}}{{errorCodes}}
            """");
    }

    private static string GenerateExplicitSql(FullNetCrudSchema schema)
    {
        var projection = string.Join(
            ",\n            ",
            schema.Columns.Select(column => column.DatabaseName == column.ClrPropertyName
                ? column.DatabaseName : $"{column.DatabaseName} AS {column.ClrPropertyName}"));
        var tenantPredicate = schema.IsTenantScoped
            ? "\n            AND TenantId = @TenantId"
            : string.Empty;
        var deletedPredicate =
            schema.EntityCapabilities.DeleteMode
                == FullNetCrudDeleteMode.SoftDelete
                ? "\n            AND IsDeleted = 0"
                : string.Empty;
        var countPredicates = new List<string>();
        if (schema.IsTenantScoped)
        {
            countPredicates.Add("TenantId = @TenantId");
        }

        if (schema.EntityCapabilities.DeleteMode
            == FullNetCrudDeleteMode.SoftDelete)
        {
            countPredicates.Add("IsDeleted = 0");
        }

        var countWhere = countPredicates.Count == 0
            ? string.Empty
            : "\n        WHERE " + string.Join(
                "\n            AND ",
                countPredicates);
        var insertColumns = string.Join(
            ", ",
            schema.Columns.Select(column => column.DatabaseName));
        var insertParameters = string.Join(
            ", ",
            schema.Columns.Select(column => $"@{column.DatabaseName}"));
        const string orderBy = "Id";
        var updateSql = GenerateExplicitUpdateSql(
            schema,
            tenantPredicate,
            deletedPredicate);
        var deleteSql = GenerateExplicitDeleteSql(
            schema,
            tenantPredicate,
            deletedPredicate);
        var dataUsing = schema.DataScope != FullNetCrudDataScope.Unspecified
            ? "using Full.NET.Data.Abstractions;\n\n"
            : string.Empty;
        var statements =
            CrudListQueryGenerator.Sql(schema, projection) + CrudBackendFeatureGenerator.GenerateSqlStatementMembers(schema);

        return Normalize(
            $$""""
            {{dataUsing}}namespace {{schema.RootNamespace}}.Generated;

            public static class {{schema.ClrTypeName}}Sql
            {
                /// <summary>按主键查询单条实体，含租户与软删除过滤。</summary>
                public const string FindById = """
                    SELECT
                        {{projection}}
                    FROM {{schema.DatabaseTableName}}
                    WHERE Id = @Id{{tenantPredicate}}{{deletedPredicate}};
                    """;

                /// <summary>统计实体总数，含租户与软删除过滤。</summary>
                public const string Count = """
                    SELECT COUNT(1)
                    FROM {{schema.DatabaseTableName}}{{countWhere}};
                    """;

                /// <summary>SQL Server 分页列表查询，按 Id 升序，含租户与软删除过滤。</summary>
                public const string ListSqlServer = """
                    SELECT
                        {{projection}}
                    FROM {{schema.DatabaseTableName}}
                    WHERE 1 = 1{{tenantPredicate}}{{deletedPredicate}}
                    ORDER BY {{orderBy}}
                    OFFSET @Offset ROWS
                    FETCH NEXT @PageSize ROWS ONLY;
                    """;

                /// <summary>MySQL 分页列表查询，按 Id 升序，含租户与软删除过滤。</summary>
                public const string ListMySql = """
                    SELECT
                        {{projection}}
                    FROM {{schema.DatabaseTableName}}
                    WHERE 1 = 1{{tenantPredicate}}{{deletedPredicate}}
                    ORDER BY {{orderBy}}
                    LIMIT @PageSize OFFSET @Offset;
                    """;

                /// <summary>插入实体记录。</summary>
                public const string Insert = """
                    INSERT INTO {{schema.DatabaseTableName}} (
                        {{insertColumns}})
                    VALUES (
                        {{insertParameters}});
                    """;{{updateSql}}{{deleteSql}}{{statements}}
            }
            """");
    }

    private static string GenerateExplicitUpdateSql(
        FullNetCrudSchema schema,
        string tenantPredicate,
        string deletedPredicate)
    {
        if (!schema.EntityCapabilities.CanUpdate)
        {
            return string.Empty;
        }

        var assignments = WritableColumns(schema)
            .Select(column =>
                $"{column.DatabaseName} = @{column.DatabaseName}")
            .ToList();
        if (schema.EntityCapabilities.HasUpdatedAudit)
        {
            assignments.Add("UpdatedAtUtc = @UpdatedAtUtc");
            assignments.Add("UpdatedById = @UpdatedById");
        }

        if (schema.HasVersion)
        {
            assignments.Add("Version = Version + 1");
        }

        if (assignments.Count == 0)
        {
            throw new ArgumentException(
                "可更新实体至少需要一个业务字段、更新审计或 Version。",
                nameof(schema));
        }

        var versionPredicate = schema.HasVersion
            ? "\n            AND Version = @Version"
            : string.Empty;
        return $$""""


                /// <summary>更新实体字段，含租户、乐观锁版本与软删除过滤。</summary>
                public const string Update = """
                    UPDATE {{schema.DatabaseTableName}}
                    SET {{string.Join(",\n            ", assignments)}}
                    WHERE Id = @Id{{tenantPredicate}}{{versionPredicate}}{{deletedPredicate}};
                    """;
            """";
    }

    private static string GenerateExplicitDeleteSql(
        FullNetCrudSchema schema,
        string tenantPredicate,
        string deletedPredicate)
    {
        if (!schema.EntityCapabilities.CanDelete)
        {
            return string.Empty;
        }

        var versionPredicate = schema.HasVersion
            ? "\n            AND Version = @Version"
            : string.Empty;
        if (schema.EntityCapabilities.DeleteMode
            == FullNetCrudDeleteMode.HardDelete)
        {
            return $$""""


                /// <summary>硬删除实体，含租户与乐观锁版本校验。</summary>
                public const string Delete = """
                    DELETE FROM {{schema.DatabaseTableName}}
                    WHERE Id = @Id{{tenantPredicate}}{{versionPredicate}};
                    """;
            """";
        }

        var assignments = new List<string> { "IsDeleted = 1" };
        if (schema.EntityCapabilities.HasDeletedAudit)
        {
            assignments.Add("DeletedAtUtc = @DeletedAtUtc");
            assignments.Add("DeletedById = @DeletedById");
        }

        if (schema.HasVersion)
        {
            assignments.Add("Version = Version + 1");
        }

        return $$""""


                /// <summary>软删除实体（置 IsDeleted=1），含租户、乐观锁版本与软删除过滤。</summary>
                public const string Delete = """
                    UPDATE {{schema.DatabaseTableName}}
                    SET {{string.Join(",\n            ", assignments)}}
                    WHERE Id = @Id{{tenantPredicate}}{{versionPredicate}}{{deletedPredicate}};
                    """;
            """";
    }

    private static string GenerateExplicitVueClient(FullNetCrudSchema schema)
    {
        var responseProperties = RenderTypeScriptProperties(schema.Columns);
        var writableColumns = WritableColumns(schema).ToArray();
        var createProperties = RenderTypeScriptProperties(writableColumns);
        var updateType = schema.EntityCapabilities.CanUpdate
            ? $$"""


            export interface Update{{schema.ClrTypeName}}Request {
            {{RenderTypeScriptProperties(
                writableColumns.Concat(
                    schema.HasVersion
                        ? [RequiredColumn(schema, "Version")]
                        : []))}}
            }
            """
            : string.Empty;
        var deleteType = schema.EntityCapabilities.CanDelete
            && schema.HasVersion
            ? $$"""


            export interface Delete{{schema.ClrTypeName}}Request {
            {{RenderTypeScriptProperties([RequiredColumn(schema, "Version")])}}
            }
            """
            : string.Empty;
        var updateMember = schema.EntityCapabilities.CanUpdate
            ? $$"""
                update: (id: string, input: Update{{schema.ClrTypeName}}Request) =>
                  request<{{schema.ClrTypeName}}Response>(
                    `${basePath}/${encodeURIComponent(id)}`,
                    jsonRequest('PUT', input)
                  ),
            """
            : string.Empty;
        var deleteArgument = schema.HasVersion
            ? $", input: Delete{schema.ClrTypeName}Request"
            : string.Empty;
        var deleteInit = schema.HasVersion
            ? "jsonRequest('POST', input)"
            : "{ method: 'POST' }";
        var deleteMember = schema.EntityCapabilities.CanDelete
            ? $$"""
                delete: (id: string{{deleteArgument}}) =>
                  request<{{schema.ClrTypeName}}Response>(
                    `${basePath}/${encodeURIComponent(id)}/delete`,
                    {{deleteInit}}
                  ),
            """
            : string.Empty;
        var apiPath = $"/api/v1/{schema.ModuleKey}/{schema.ApiResourceName}";
        var apiFactoryName = HttpSegmentToPascalCase(schema.ApiResourceName);

        return Normalize(
            $$"""
            export interface {{schema.ClrTypeName}}Response {
            {{responseProperties}}
            }

            export interface Create{{schema.ClrTypeName}}Request {
            {{createProperties}}
            }{{updateType}}{{deleteType}}

            export interface GeneratedPage<T> {
              items: T[];
              page: number;
              pageSize: number;
              total: number;
            }

            export type GeneratedRequest = <T>(
              path: string,
              init?: RequestInit
            ) => Promise<T>;

            export const {{LowerFirst(schema.ClrTypeName)}}Permissions = {
              read: '{{schema.ReadPermission}}',
              create: '{{schema.CreatePermission}}',
              update: '{{schema.UpdatePermission}}',
              disable: '{{schema.DisablePermission}}',
              write: '{{schema.WritePermission}}'
            } as const;

            export function create{{apiFactoryName}}Api(
              request: GeneratedRequest
            ) {
              const basePath = '{{apiPath}}';
              return {
                list: (page = 1, pageSize = 20) =>
                  request<GeneratedPage<{{schema.ClrTypeName}}Response>>(
                    `${basePath}?page=${page}&pageSize=${pageSize}`
                  ),
                create: (input: Create{{schema.ClrTypeName}}Request) =>
                  request<{{schema.ClrTypeName}}Response>(basePath, jsonRequest('POST', input)),
            {{IndentLines(updateMember + deleteMember, 4)}}
              };
            }

            function jsonRequest(method: 'POST' | 'PUT', body: unknown): RequestInit {
              return {
                method,
                headers: { 'content-type': 'application/json' },
                body: JSON.stringify(body)
              };
            }
            """);
    }

    private static string GenerateExplicitLayuiClient(FullNetCrudSchema schema)
    {
        var apiPath = $"/api/v1/{schema.ModuleKey}/{schema.ApiResourceName}";
        var apiFactoryName = HttpSegmentToPascalCase(schema.ApiResourceName);
        var updateMember = schema.EntityCapabilities.CanUpdate
            ? """
                update(id, input) {
                  return request(
                    `${basePath}/${encodeURIComponent(id)}`,
                    jsonRequest('PUT', input)
                  );
                },
            """
            : string.Empty;
        var deleteParameters = schema.HasVersion ? "id, input" : "id";
        var deleteInit = schema.HasVersion
            ? "jsonRequest('POST', input)"
            : "{ method: 'POST' }";
        var deleteMember = schema.EntityCapabilities.CanDelete
            ? $$"""
                delete({{deleteParameters}}) {
                  return request(
                    `${basePath}/${encodeURIComponent(id)}/delete`,
                    {{deleteInit}}
                  );
                },
            """
            : string.Empty;

        return Normalize(
            $$"""
            export const {{LowerFirst(schema.ClrTypeName)}}Permissions = Object.freeze({
              read: '{{schema.ReadPermission}}',
              create: '{{schema.CreatePermission}}',
              update: '{{schema.UpdatePermission}}',
              disable: '{{schema.DisablePermission}}',
              write: '{{schema.WritePermission}}'
            });

            export function create{{apiFactoryName}}Api(request) {
              const basePath = '{{apiPath}}';
              return Object.freeze({
                list(page = 1, pageSize = 20) {
                  return request(`${basePath}?page=${page}&pageSize=${pageSize}`);
                },
                create(input) {
                  return request(basePath, jsonRequest('POST', input));
                },
            {{IndentLines(updateMember + deleteMember, 4)}}
              });
            }

            function jsonRequest(method, body) {
              return {
                method,
                headers: { 'content-type': 'application/json' },
                body: JSON.stringify(body)
              };
            }
            """);
    }

    private static string RenderCSharpParameters(IEnumerable<FullNetColumn> columns) =>
        string.Join(
            ",\n",
            columns.Select(column =>
                $"    {CSharpSerializationAttributes(column)} "
                + $"{CSharpType(column)} {column.ClrPropertyName}"));

    private static string RenderTypeScriptProperties(
        IEnumerable<FullNetColumn> columns) =>
        string.Join(
            "\n",
            columns.Select(column =>
                $"  {column.JsonPropertyName}: {TypeScriptType(column)}"
                + $"{(column.IsNullable ? " | null" : string.Empty)};"));

    /// <summary>
    /// Legacy 模式下可写入列：排除主键、租户、版本与创建审计，保留更新审计与软删除标记。
    /// </summary>
    private static IEnumerable<FullNetColumn> MutableColumns(FullNetCrudSchema schema) =>
        schema.Columns.Where(column =>
            column.DatabaseName is not "Id"
            and not "TenantId"
            and not "Version"
            and not "CreatedAtUtc");

    /// <summary>
    /// 显式模式下可写入列：在 MutableColumns 基础上额外排除更新/删除审计与软删除、组织单元字段，这些由生成器自动填充。
    /// </summary>
    private static IEnumerable<FullNetColumn> WritableColumns(
        FullNetCrudSchema schema) =>
        schema.Columns.Where(column =>
            column.DatabaseName is not "Id"
            and not "TenantId"
            and not "Version"
            and not "CreatedAtUtc"
            and not "CreatedById"
            and not "UpdatedAtUtc"
            and not "UpdatedById"
            and not "IsDeleted"
            and not "DeletedAtUtc"
            and not "DeletedById"
            and not "OrganizationUnitId");

    internal static IReadOnlyList<FullNetColumn> FormRequestColumns(FullNetCrudSchema schema) =>
        (schema.UsesLegacyEntityCapabilities ? MutableColumns(schema) : WritableColumns(schema)).ToArray();

    /// <summary>
    /// 按数据库列名精确取列；缺失时由 Single 抛出 InvalidOperationException，表示 Schema 违反版本/审计字段不变量。
    /// </summary>
    private static FullNetColumn RequiredColumn(
        FullNetCrudSchema schema,
        string databaseName) =>
        schema.Columns.Single(column => column.DatabaseName == databaseName);

    private static string CSharpType(FullNetColumn column)
    {
        var type = column.ScalarType switch
        {
            FullNetScalarType.Uuid => "Guid",
            FullNetScalarType.String => "string",
            FullNetScalarType.Int32 => "int",
            FullNetScalarType.Int64 => "long",
            FullNetScalarType.Boolean => "bool",
            FullNetScalarType.DateTimeUtc => "DateTimeOffset",
            FullNetScalarType.Decimal => "decimal",
            _ => throw new ArgumentOutOfRangeException(
                nameof(column),
                column.ScalarType,
                "不支持的 CRUD 标量类型。"),
        };
        return column.IsNullable ? $"{type}?" : type;
    }

    private static string TypeScriptType(FullNetColumn column) =>
        column.ScalarType switch
        {
            FullNetScalarType.Uuid or FullNetScalarType.String
                or FullNetScalarType.DateTimeUtc or FullNetScalarType.Int64
                or FullNetScalarType.Decimal => "string",
            FullNetScalarType.Int32 => "number",
            FullNetScalarType.Boolean => "boolean",
            _ => throw new ArgumentOutOfRangeException(
                nameof(column),
                column.ScalarType,
                "不支持的 CRUD 标量类型。"),
        };

    internal static string CSharpSerializationAttributes(FullNetColumn column)
    {
        var converter = column.ScalarType switch
        {
            FullNetScalarType.Int64 => column.IsNullable ? "NullableStringInt64JsonConverter" : "StringInt64JsonConverter",
            FullNetScalarType.Decimal => column.IsNullable ? "NullableStringDecimalJsonConverter" : "StringDecimalJsonConverter",
            FullNetScalarType.DateTimeUtc => column.IsNullable ? "NullableUtcDateTimeJsonConverter" : "UtcDateTimeJsonConverter",
            _ => null,
        };
        var conversion = converter is null ? string.Empty : $", JsonConverter(typeof(Full.NET.Hosting.Serialization.{converter}))";
        return $"[property: JsonPropertyName(\"{column.JsonPropertyName}\")"
            + (column.IsNullable ? string.Empty : ", JsonRequired") + $"{conversion}]";
    }

    private static string HttpSegmentToPascalCase(string value) =>
        string.Concat(value.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries).Select(UpperFirst));

    private static string UpperFirst(string value) =>
        string.Concat(char.ToUpperInvariant(value[0]), value[1..]);

    private static string LowerFirst(string value) =>
        string.Concat(char.ToLowerInvariant(value[0]), value[1..]);

    private static string IndentLines(string content, int spaces)
    {
        var indentation = new string(' ', spaces);
        return indentation + content.Replace(
            "\n",
            $"\n{indentation}",
            StringComparison.Ordinal);
    }

    /// <summary>
    /// 统一生成产物的行尾为 LF 并保证末尾恰好一个换行符，使跨平台输出字节级稳定。
    /// </summary>
    private static string Normalize(string content)
    {
        var builder = new StringBuilder(content.Length + 1);
        builder.Append(content.Replace("\r\n", "\n", StringComparison.Ordinal)
            .TrimEnd('\r', '\n'));
        builder.Append('\n');
        return builder.ToString();
    }

    /// <summary>
    /// 校验显式能力模式下关系场景的前置条件；Legacy 模式直接放行。
    /// </summary>
    private static void EnsureSupportedExplicitCapabilities(
        FullNetCrudSchema schema)
    {
        if (schema.UsesLegacyEntityCapabilities)
        {
            return;
        }

        if (schema.Scene == FullNetCrudScene.Tree)
        {
            return;
        }

        if (schema.Scene is FullNetCrudScene.MasterDetail
            or FullNetCrudScene.ManyToMany)
        {
            EnsureRelationalGenerationReady(schema);
        }
    }

    /// <summary>
    /// 关系场景必须显式声明同作用域、复合键与级联语义，禁止跨模块猜测。
    /// </summary>
    private static void EnsureRelationalGenerationReady(FullNetCrudSchema schema)
    {
        if (schema.Relationships.Count == 0)
        {
            throw new NotSupportedException(
                "关系场景必须声明本模块聚合关系后再生成可执行产物。");
        }

        foreach (var relationship in schema.Relationships)
        {
            if (relationship.PrincipalDataScope != schema.DataScope
                || relationship.DependentDataScope != schema.DataScope)
            {
                throw new NotSupportedException(
                    "跨模块或跨数据作用域关系继续禁止生成可执行产物。");
            }

            if (relationship.CompositeKeyColumnNames is not { Count: > 0 }
                || relationship.CascadeDelete is null)
            {
                throw new NotSupportedException(
                    "关系场景必须等待聚合事务、复合键和级联语义显式声明后再生成可执行产物。");
            }
            FullNetCrudRelationshipResolver.Validate(schema, relationship);
        }
    }
}
