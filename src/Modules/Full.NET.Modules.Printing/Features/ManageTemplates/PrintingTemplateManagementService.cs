using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Printing.Contracts;
using Full.NET.Modules.Printing.Domain;
using Full.NET.Modules.Printing.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Printing.Features.ManageTemplates;

/// <summary>打印模板草稿维护与发布版本。</summary>
internal sealed class PrintingTemplateManagementService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    PrintingTemplateQueryService queries,
    IClock clock,
    IIdGenerator idGenerator,
    IOptions<DatabaseOptions> database,
    PrintingFormSchemaCatalog catalog)
{
    public Task<Result<PrintingTemplateResponse>> CreateAsync(
        CreatePrintingTemplateRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(token => CreateCoreAsync(request, token), cancellationToken);

    public Task<Result<PrintingTemplateResponse>> UpdateAsync(
        Guid templateId,
        UpdatePrintingTemplateRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(token => UpdateCoreAsync(templateId, request, token), cancellationToken);

    public Task<Result<PrintingTemplateVersionResponse>> PublishAsync(
        Guid templateId,
        Guid publishedByUserId,
        PublishPrintingTemplateRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => PublishCoreAsync(templateId, publishedByUserId, request, token),
            cancellationToken);

    private async Task<Result<PrintingTemplateResponse>> CreateCoreAsync(
        CreatePrintingTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var validation = ValidateDraft(request.TemplateKey, request.Name, request.FormSchemaKey, request.LayoutHtml);
        if (!validation.IsSuccess)
        {
            return Result<PrintingTemplateResponse>.Failure(validation.Error!);
        }
        var sanitized = SanitizeLayout(request.LayoutHtml, cancellationToken);
        if (!sanitized.IsSuccess) return Result<PrintingTemplateResponse>.Failure(sanitized.Error!);

        var existing = await queryExecutor.QuerySingleOrDefaultAsync<PrintingTemplateRecord>(
                PrintingTemplateSql.FindTemplateByKey,
                PrintingSqlParameters.Create([("TemplateKey", request.TemplateKey.Trim())]),
                cancellationToken)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (existing is not null)
        {
            return Result<PrintingTemplateResponse>.Failure(new Error(
                PrintingErrorCodes.TemplateKeyConflict,
                "The printing template key already exists.",
                ErrorType.Conflict));
        }

        var templateId = idGenerator.NewId();
        var now = clock.UtcNow;
        await commandExecutor.ExecuteAsync(
                PrintingTemplateSql.InsertTemplate,
                PrintingSqlParameters.Create([
                    ("Id", templateId),
                    ("TemplateKey", request.TemplateKey.Trim()),
                    ("Name", request.Name.Trim()),
                    ("FormSchemaKey", request.FormSchemaKey.Trim()),
                    ("LayoutHtml", sanitized.Value),
                    ("LatestPublishedVersionNumber", 0),
                    ("IsEnabled", request.IsEnabled),
                    ("CreatedAtUtc", now),
                    ("UpdatedAtUtc", null),
                    ("Version", 1)]),
                cancellationToken)
            .ConfigureAwait(false);

        return await queries.GetByIdAsync(templateId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<PrintingTemplateResponse>> UpdateCoreAsync(
        Guid templateId,
        UpdatePrintingTemplateRequest request,
        CancellationToken cancellationToken)
    {
        // 与两库现有列宽一致，先拒绝空名称和超限输入，避免将输入错误交给数据库变成 500。
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 128)
            return Result<PrintingTemplateResponse>.Failure(InvalidTemplate("The template name must contain 1 to 128 characters.").Error!);
        var layoutValidation = ValidateLayoutHtml(request.LayoutHtml);
        if (!layoutValidation.IsSuccess)
        {
            return Result<PrintingTemplateResponse>.Failure(layoutValidation.Error!);
        }
        var sanitized = SanitizeLayout(request.LayoutHtml, cancellationToken);
        if (!sanitized.IsSuccess) return Result<PrintingTemplateResponse>.Failure(sanitized.Error!);

        var record = await queryExecutor.QuerySingleOrDefaultAsync<PrintingTemplateRecord>(
                database.Value.Provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle ? PrintingTemplateSql.LockTemplateMySql : PrintingTemplateSql.LockTemplateSqlServer,
                PrintingSqlParameters.Create([("TemplateId", templateId)]),
                cancellationToken)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (record is null)
        {
            return NotFoundTemplate();
        }

        if (record.Version != request.Version)
        {
            return VersionConflict();
        }

        var affected = await commandExecutor.ExecuteAsync(
                PrintingTemplateSql.UpdateTemplate,
                PrintingSqlParameters.Create([
                    ("Id", templateId),
                    ("Name", request.Name.Trim()),
                    ("LayoutHtml", sanitized.Value),
                    ("IsEnabled", request.IsEnabled),
                    ("UpdatedAtUtc", clock.UtcNow),
                    ("Version", request.Version)]),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected == 0)
        {
            return VersionConflict();
        }

        return await queries.GetByIdAsync(templateId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<PrintingTemplateVersionResponse>> PublishCoreAsync(
        Guid templateId,
        Guid publishedByUserId,
        PublishPrintingTemplateRequest request,
        CancellationToken cancellationToken)
    {
        if (request.ChangeNote?.Trim().Length > 512)
            return Result<PrintingTemplateVersionResponse>.Failure(InvalidTemplate("The publication note cannot exceed 512 characters.").Error!);
        var record = await queryExecutor.QuerySingleOrDefaultAsync<PrintingTemplateRecord>(
                database.Value.Provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle ? PrintingTemplateSql.LockTemplateMySql : PrintingTemplateSql.LockTemplateSqlServer,
                PrintingSqlParameters.Create([("TemplateId", templateId)]),
                cancellationToken)
            .ConfigureAwait(false);
        if (record is null)
        {
            return NotFoundVersion();
        }

        if (record.Version != request.Version)
        {
            return VersionConflictVersion();
        }

        if (catalog.TryGet(record.FormSchemaKey) is null)
        {
            return Result<PrintingTemplateVersionResponse>.Failure(new Error(
                PrintingErrorCodes.TemplateInvalid,
                "The printing form schema is invalid.",
                ErrorType.Validation));
        }

        var layoutValidation = ValidateLayoutHtml(record.LayoutHtml);
        if (!layoutValidation.IsSuccess)
        {
            return Result<PrintingTemplateVersionResponse>.Failure(layoutValidation.Error!);
        }

        var versionNumber = record.LatestPublishedVersionNumber + 1;
        var versionId = idGenerator.NewId();
        var now = clock.UtcNow;
        await commandExecutor.ExecuteAsync(
                PrintingTemplateSql.InsertVersion,
                PrintingSqlParameters.Create([
                    ("Id", versionId),
                    ("TemplateId", templateId),
                    ("VersionNumber", versionNumber),
                    ("LayoutHtml", record.LayoutHtml),
                    ("ChangeNote", NormalizeOptional(request.ChangeNote)),
                    ("PublishedByUserId", publishedByUserId),
                    ("PublishedAtUtc", now)]),
                cancellationToken)
            .ConfigureAwait(false);

        var affected = await commandExecutor.ExecuteAsync(
                PrintingTemplateSql.PublishTemplate,
                PrintingSqlParameters.Create([
                    ("TemplateId", templateId),
                    ("LatestPublishedVersionNumber", versionNumber),
                    ("UpdatedAtUtc", now),
                    ("Version", request.Version)]),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected == 0)
        {
            return VersionConflictVersion();
        }

        return await queries.GetVersionAsync(templateId, versionNumber, cancellationToken).ConfigureAwait(false);
    }

    private Result<bool> ValidateDraft(
        string templateKey,
        string name,
        string formSchemaKey,
        string layoutHtml)
    {
        if (string.IsNullOrWhiteSpace(templateKey) || string.IsNullOrWhiteSpace(name))
        {
            return InvalidTemplate("Template key and name are required.");
        }
        // TemplateKey 在 SQL Server 是非 Unicode 机器码；双库均接受同一 ASCII 标识集合。
        if (templateKey.Trim().Length > 128 || name.Trim().Length > 128
            || !templateKey.Trim().All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'))
            return InvalidTemplate("The template key must be an ASCII machine key up to 128 characters, and the name must not exceed 128 characters.");

        if (catalog.TryGet(formSchemaKey) is null)
        {
            return InvalidTemplate("The printing form schema was not found.");
        }

        return ValidateLayoutHtml(layoutHtml);
    }

    private static Result<bool> ValidateLayoutHtml(string layoutHtml)
    {
        if (string.IsNullOrWhiteSpace(layoutHtml))
        {
            return InvalidTemplate("Layout HTML is required.");
        }

        if (layoutHtml.Length > PrintingLayoutPolicy.MaxLayoutHtmlLength)
        {
            return Result<bool>.Failure(new Error(
                PrintingErrorCodes.LayoutHtmlInvalid,
                "Layout HTML exceeds the maximum allowed length.",
                ErrorType.Validation));
        }

        return Result<bool>.Success(true);
    }

    /// <summary>保存前将有界预处理故障转换为校验结果；取消仍向外传播。</summary>
    /// <param name="layout">已通过草稿长度检查的布局。</param>
    /// <param name="token">当前写入取消令牌。</param>
    private static Result<string> SanitizeLayout(string layout, CancellationToken token)
    {
        try { return Result<string>.Success(PrintingHtmlRenderer.SanitizeLayoutHtml(layout, token)); }
        catch (PrintingRenderingLimitException exception)
        {
            token.ThrowIfCancellationRequested();
            return Result<string>.Failure(new Error(exception.Code,
                "The printing layout exceeds the supported preprocessing limits.", ErrorType.Validation));
        }
    }

    private static string? NormalizeOptional(string? value)
    {
        var normalized = value?.Trim();
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }

    private static Result<PrintingTemplateResponse> NotFoundTemplate() =>
        Result<PrintingTemplateResponse>.Failure(new Error(
            PrintingErrorCodes.TemplateNotFound,
            "The printing template was not found.",
            ErrorType.NotFound));

    private static Result<PrintingTemplateVersionResponse> NotFoundVersion() =>
        Result<PrintingTemplateVersionResponse>.Failure(new Error(
            PrintingErrorCodes.TemplateNotFound,
            "The printing template was not found.",
            ErrorType.NotFound));

    private static Result<PrintingTemplateResponse> VersionConflict() =>
        Result<PrintingTemplateResponse>.Failure(new Error(
            PrintingErrorCodes.TemplateConcurrencyConflict,
            "The printing template was modified by another request.",
            ErrorType.Conflict));

    private static Result<PrintingTemplateVersionResponse> VersionConflictVersion() =>
        Result<PrintingTemplateVersionResponse>.Failure(new Error(
            PrintingErrorCodes.TemplateConcurrencyConflict,
            "The printing template was modified by another request.",
            ErrorType.Conflict));

    private static Result<bool> InvalidTemplate(string message) =>
        Result<bool>.Failure(new Error(
            PrintingErrorCodes.TemplateInvalid,
            message,
            ErrorType.Validation));
}
