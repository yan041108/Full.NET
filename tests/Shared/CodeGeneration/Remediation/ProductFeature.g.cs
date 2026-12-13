#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Extensions.Options;

namespace Acme.Remediation.Generated;

internal sealed partial class ProductQueryService(
    IQueryExecutor queryExecutor,
    IMultiResultQueryExecutor multiResultQueryExecutor,
    IOptions<DatabaseOptions> databaseOptions)
{

            public async Task<Result<PagedResult<ProductResponse>>> ListAsync(
                int page,
                int pageSize,
                CancellationToken cancellationToken = default,
                ProductListQuery? query = null)
            {
                    query ??= new();
                if (query.Validate() is { } queryError)
                    return Result<PagedResult<ProductResponse>>.Failure(queryError);
                page = Math.Max(page, 1);
                pageSize = Math.Clamp(pageSize, 1, 100);
                var offset = (long)(page - 1) * pageSize;
                var statement = databaseOptions.Value.Provider switch
                {
                    DatabaseProvider.SqlServer =>
                        ProductSql.PageSqlServerStatement,
                    DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle =>
                        ProductSql.PageMySqlStatement,
                    _ => throw new InvalidOperationException(
                        "The configured database provider is not supported."),
                };
                var pageResult = await multiResultQueryExecutor.QueryMultipleAsync(
                        statement,
                        query.Parameters(offset, pageSize, databaseOptions.Value.Provider),
                        async (reader, _) =>
                        {
                            var total = await reader.ReadSingleOrDefaultAsync<long>()
                                .ConfigureAwait(false);
                            var rows = await reader
                                .ReadAsync<ProductRecord>()
                                .ConfigureAwait(false);
                            return (Total: total, Rows: rows);
                        },
                        cancellationToken)
                    .ConfigureAwait(false);
                return Result<PagedResult<ProductResponse>>.Success(
                    new PagedResult<ProductResponse>(
                        pageResult.Rows.Select(Map).ToArray(),
                        page,
                        pageSize,
                        pageResult.Total));
            }

            public async Task<Result<ProductResponse>> GetByIdAsync(
                Guid productId,
                CancellationToken cancellationToken = default)
            {
                var record = await queryExecutor
                    .QuerySingleOrDefaultAsync<ProductRecord>(
                        ProductSql.FindByIdStatement,
                        new Dictionary<string, object?> { ["Id"] = productId },
                        cancellationToken)
                    .ConfigureAwait(false);
                return record is null
                    ? NotFound()
                    : Result<ProductResponse>.Success(Map(record));
            }

        internal Task<Result<ProductResponse>> FindByIdAsync(
            Guid productId,
            CancellationToken cancellationToken = default) =>
            GetByIdAsync(productId, cancellationToken);

    private static ProductResponse Map(
        ProductRecord record) =>
        new(
            record.Id,
            record.TenantId,
            record.Name,
            record.ProductNumber,
            record.Price,
            record.OptionalCode,
            record.Version,
            record.IsDeleted,
            record.DeletedAtUtc,
            record.DeletedById);

    private static Result<ProductResponse> NotFound() =>
        ProductFeatureErrors.NotFound();

}

internal sealed partial class ProductManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    ProductQueryService queries,
    ICurrentTenant currentTenant,
    IClock clock,
    IIdGenerator idGenerator)
{
    private async Task<Result<ProductResponse>> ExecuteWriteAsync(
        Func<CancellationToken, Task<Result<ProductResponse>>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            return await transaction.ExecuteResultAsync(action, cancellationToken).ConfigureAwait(false);
        }
        catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            return Result<ProductResponse>.Failure(new Error(
                "catalog.products.unique_conflict",
                "The unique field value already exists.", ErrorType.Conflict));
        }
    }
    public Task<Result<ProductResponse>> CreateAsync(
        CreateProductRequest request,
Guid actorUserId,
CancellationToken cancellationToken = default) =>
        ExecuteWriteAsync(
            token => CreateCoreAsync(
                request,
                actorUserId,

                token),
            cancellationToken);

    private async Task<Result<ProductResponse>> CreateCoreAsync(
        CreateProductRequest request,
Guid actorUserId,
CancellationToken cancellationToken = default)
    {
        EnsureTenantContext();
        var validationError = ValidateWriteRequest(
            request.Name,
            request.Price,
            request.OptionalCode);
        if (validationError is not null)
        {
            return validationError;
        }

        Error? domainError = null;
        ValidateCreateDomain(request, ref domainError);
        if (domainError is not null) return Result<ProductResponse>.Failure(domainError);
        var productId = idGenerator.NewId();

        var nameUniqueError = await EnsureUniqueNameAsync(
            productId,
            request.Name,
            cancellationToken)
            .ConfigureAwait(false);
        if (nameUniqueError is not null)
        {
            return nameUniqueError;
        }

        var productNumberUniqueError = await EnsureUniqueProductNumberAsync(
            productId,
            request.ProductNumber,
            cancellationToken)
            .ConfigureAwait(false);
        if (productNumberUniqueError is not null)
        {
            return productNumberUniqueError;
        }

        var optionalCodeUniqueError = await EnsureUniqueOptionalCodeAsync(
            productId,
            request.OptionalCode,
            cancellationToken)
            .ConfigureAwait(false);
        if (optionalCodeUniqueError is not null)
        {
            return optionalCodeUniqueError;
        }

        var affectedRows = await commandExecutor.ExecuteAsync(
                ProductSql.InsertStatement,
                new Dictionary<string, object?>
                {
                    ["Id"] = productId,
                    ["Name"] = request.Name,
                    ["ProductNumber"] = request.ProductNumber,
                    ["Price"] = request.Price,
                    ["OptionalCode"] = request.OptionalCode,
                    ["Version"] = 1L,
                    ["IsDeleted"] = false,
                    ["DeletedAtUtc"] = (DateTimeOffset?)null,
                    ["DeletedById"] = (Guid?)null
                },
                cancellationToken)
            .ConfigureAwait(false);
        if (affectedRows != 1)
        {
            throw new InvalidOperationException(
                "The generated insert must affect exactly one row.");
        }

        return await queries.FindByIdAsync(
                productId,
                cancellationToken)
            .ConfigureAwait(false);
    }


    // 领域读取只在存在实现时执行，普通生成 CRUD 不增加数据库往返。
    partial void ValidateUpdateDomain(Guid id, UpdateProductRequest request, bool aggregateWrite,
        CancellationToken cancellationToken, ref Task<Error?>? validation);

    public Task<Result<ProductResponse>> UpdateAsync(
        Guid productId,
        UpdateProductRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default) =>
        ExecuteWriteAsync(
            token => UpdateCoreAsync(
                productId,
                request,
                actorUserId,
                token),
            cancellationToken);

    private async Task<Result<ProductResponse>> UpdateCoreAsync(
        Guid productId,
        UpdateProductRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken, bool aggregateWrite = false)
    {
        EnsureTenantContext();
    var validationError = ValidateWriteRequest(
        request.Name,
        request.Price,
        request.OptionalCode);
    if (validationError is not null)
    {
        return validationError;
    }

        var nameUniqueError = await EnsureUniqueNameAsync(
            productId,
            request.Name,
            cancellationToken)
            .ConfigureAwait(false);
        if (nameUniqueError is not null)
        {
            return nameUniqueError;
        }

        var productNumberUniqueError = await EnsureUniqueProductNumberAsync(
            productId,
            request.ProductNumber,
            cancellationToken)
            .ConfigureAwait(false);
        if (productNumberUniqueError is not null)
        {
            return productNumberUniqueError;
        }

        var optionalCodeUniqueError = await EnsureUniqueOptionalCodeAsync(
            productId,
            request.OptionalCode,
            cancellationToken)
            .ConfigureAwait(false);
        if (optionalCodeUniqueError is not null)
        {
            return optionalCodeUniqueError;
        }

        Task<Error?>? domainValidation = null;
        ValidateUpdateDomain(productId, request, aggregateWrite, cancellationToken, ref domainValidation);
        if (domainValidation is not null)
        {
            var domainError = await domainValidation.ConfigureAwait(false);
            if (domainError is not null)
            {
                return Result<ProductResponse>.Failure(domainError);
            }
        }

        var affectedRows = await commandExecutor.ExecuteAsync(
                ProductSql.UpdateStatement,
                new Dictionary<string, object?>
                {
                    ["Id"] = productId,
                    ["Name"] = request.Name,
                    ["ProductNumber"] = request.ProductNumber,
                    ["Price"] = request.Price,
                    ["OptionalCode"] = request.OptionalCode,
                    ["Version"] = request.Version
                },
                cancellationToken)
            .ConfigureAwait(false);
        if (affectedRows != 1)
        {
            return await ResolveWriteFailureAsync(
                    productId,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        return await queries.FindByIdAsync(
                productId,
                cancellationToken)
            .ConfigureAwait(false);
    }

    // 删除约束先于级联写入，不能只在父行删除后判断领域状态。
    partial void ValidateDeleteDomain(ProductResponse existing, long? expectedVersion, ref Error? error);

    public Task<Result<ProductResponse>> DeleteAsync(
        Guid productId,
            DeleteProductRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => DeleteCoreAsync(
                productId, request,
                actorUserId,
                token),
            cancellationToken);

    private async Task<Result<ProductResponse>> DeleteCoreAsync(
        Guid productId,
            DeleteProductRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        EnsureTenantContext();
        var existing = await queries.FindByIdAsync(
                productId,
                cancellationToken)
            .ConfigureAwait(false);
        if (!existing.IsSuccess)
        {
            return existing;
        }


        Error? domainError = null;
        ValidateDeleteDomain(existing.Value!, request.Version, ref domainError);
        if (domainError is not null)
        {
            return Result<ProductResponse>.Failure(domainError);
        }

        await CascadeDeleteDependentsAsync(
            existing.Value!,
            actorUserId,
            cancellationToken)
            .ConfigureAwait(false);
                var affectedRows = await commandExecutor.ExecuteAsync(
                ProductSql.DeleteStatement,
                new Dictionary<string, object?>
                {
                    ["Id"] = productId,
                    ["DeletedAtUtc"] = clock.UtcNow,
                    ["DeletedById"] = actorUserId,
                    ["Version"] = request.Version
                },
                cancellationToken)
            .ConfigureAwait(false);
        if (affectedRows != 1)
        {
            return await ResolveWriteFailureAsync(
                    productId,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        return existing;
    }
    // 在独立手写 partial 文件实现领域约束；未实现时编译器移除调用。
    partial void ValidateCreateDomain(CreateProductRequest request, ref Error? error);

    private void EnsureTenantContext()
    {
        if (!currentTenant.IsAvailable
            || currentTenant.IsHost
            || currentTenant.Id is null)
        {
            throw new TenantContextMissingException(
                "catalog.tenant_context_required");
        }
    }

    private static Result<ProductResponse>? ValidateWriteRequest(
        string name,
        decimal price,
        string? optionalCode)
    {
        if (string.IsNullOrWhiteSpace(name) || name is { Length: > 64 })
        {
            return ValidationFailure("Name");
        }

        if ((price is decimal priceValue && (decimal.Round(priceValue, 2) != priceValue || priceValue <= -1000000m || priceValue >= 1000000m)))
        {
            return ValidationFailure("Price");
        }

        if (optionalCode is { Length: > 64 })
        {
            return ValidationFailure("OptionalCode");
        }
        return null;
    }

    private static Result<ProductResponse> ValidationFailure(
        string field) =>
        Result<ProductResponse>.Failure(new Error(
            ValidationErrorCodes.Failed,
            "One or more generated field constraints were not satisfied.",
            ErrorType.Validation,
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [field] = ["The field value is invalid."],
            }, null, new[] { new ValidationViolation(field, "catalog.products.invalid_field", new Dictionary<string, object?>()) }));

    private async Task<Result<ProductResponse>> ResolveWriteFailureAsync(
        Guid productId,
        CancellationToken cancellationToken)
    {
        var record = await queryExecutor
            .QuerySingleOrDefaultAsync<ProductRecord>(
                ProductSql.FindByIdStatement,
                new Dictionary<string, object?> { ["Id"] = productId },
                cancellationToken)
            .ConfigureAwait(false);
        return record is null ? NotFound() : VersionConflict();
    }

    private static Result<ProductResponse> VersionConflict() =>
        Result<ProductResponse>.Failure(new Error(
            ProductErrorCodes.VersionConflict,
            "The resource was updated concurrently.",
            ErrorType.Conflict));
private async Task<Result<ProductResponse>?> EnsureUniqueNameAsync(
    Guid productId,
    string value,
    CancellationToken cancellationToken)
{

    var existingId = await queryExecutor
        .QuerySingleOrDefaultAsync<Guid?>(
            new SqlStatement(
                "catalog.find_product_by_name",
                "SELECT Id FROM acme_catalog_product WHERE Name = @Value AND Id <> @Id AND TenantId = @TenantId",
                SqlDataScope.TenantRequired,
                SqlTenantBinding.CurrentTenantId),
            new Dictionary<string, object?>
            {
                ["Value"] = value,
                ["Id"] = productId,
                            ["TenantId"] = currentTenant.Id!.Value,
            },
            cancellationToken)
        .ConfigureAwait(false);
    return existingId is null
        ? null
        : ProductFeatureErrors.UniqueConflict();
}

private async Task<Result<ProductResponse>?> EnsureUniqueProductNumberAsync(
    Guid productId,
    int value,
    CancellationToken cancellationToken)
{

    var existingId = await queryExecutor
        .QuerySingleOrDefaultAsync<Guid?>(
            new SqlStatement(
                "catalog.find_product_by_productNumber",
                "SELECT Id FROM acme_catalog_product WHERE ProductNumber = @Value AND Id <> @Id AND TenantId = @TenantId",
                SqlDataScope.TenantRequired,
                SqlTenantBinding.CurrentTenantId),
            new Dictionary<string, object?>
            {
                ["Value"] = value,
                ["Id"] = productId,
                            ["TenantId"] = currentTenant.Id!.Value,
            },
            cancellationToken)
        .ConfigureAwait(false);
    return existingId is null
        ? null
        : ProductFeatureErrors.UniqueConflict();
}

private async Task<Result<ProductResponse>?> EnsureUniqueOptionalCodeAsync(
    Guid productId,
    string? value,
    CancellationToken cancellationToken)
{
    if (value is null) return null;
    var existingId = await queryExecutor
        .QuerySingleOrDefaultAsync<Guid?>(
            new SqlStatement(
                "catalog.find_product_by_optionalCode",
                "SELECT Id FROM acme_catalog_product WHERE OptionalCode = @Value AND Id <> @Id AND TenantId = @TenantId",
                SqlDataScope.TenantRequired,
                SqlTenantBinding.CurrentTenantId),
            new Dictionary<string, object?>
            {
                ["Value"] = value,
                ["Id"] = productId,
                            ["TenantId"] = currentTenant.Id!.Value,
            },
            cancellationToken)
        .ConfigureAwait(false);
    return existingId is null
        ? null
        : ProductFeatureErrors.UniqueConflict();
}

                private async Task CascadeDeleteDependentsAsync(
                    ProductResponse principal,
                    Guid actorUserId,
                    CancellationToken cancellationToken)
                {
        await commandExecutor.ExecuteAsync(
                new SqlStatement(
                    "catalog.cascade_delete_product_item_productId",
                    "UPDATE acme_catalog_product_item SET IsDeleted = 1, DeletedAtUtc = @DeletedAtUtc, DeletedById = @DeletedById, Version = Version + 1 WHERE ProductId = @Id AND TenantId = @TenantId AND IsDeleted = 0",
                    SqlDataScope.TenantRequired,
                    SqlTenantBinding.CurrentTenantId),
                new Dictionary<string, object?>
                {
                    ["Id"] = principal.Id,
                                    ["TenantId"] = currentTenant.Id!.Value,

                    ["DeletedAtUtc"] = clock.UtcNow,
                    ["DeletedById"] = actorUserId,
                },
                cancellationToken)
            .ConfigureAwait(false);
                }

    private static Result<ProductResponse> NotFound() =>
        ProductFeatureErrors.NotFound();
}

internal static class ProductFeatureErrors
{
    internal static Result<ProductResponse> NotFound() =>
        Result<ProductResponse>.Failure(new Error(
            ProductErrorCodes.NotFound,
            "The resource was not found.",
            ErrorType.NotFound));

internal static Result<ProductResponse> UniqueConflict() =>
    Result<ProductResponse>.Failure(new Error(
        ProductErrorCodes.UniqueConflict,
        "The unique field value already exists.",
        ErrorType.Conflict));
}
