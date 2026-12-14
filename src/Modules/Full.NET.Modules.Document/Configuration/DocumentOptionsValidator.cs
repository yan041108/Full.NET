using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Document.Configuration;

/// <summary>验证匿名分享访问和预览轮询的限流配置。</summary>
internal sealed class DocumentOptionsValidator : IValidateOptions<DocumentOptions>
{
    public ValidateOptionsResult Validate(string? name, DocumentOptions options)
    {
        if (options.AnonymousShareAccessRateLimitPermitLimitPerMinute < 1)
        {
            return ValidateOptionsResult.Fail(
                $"{DocumentOptions.SectionName}:AnonymousShareAccessRateLimitPermitLimitPerMinute must be at least 1.");
        }

        if (options.AnonymousPreviewPollRateLimitPermitLimitPerMinute is < 1 or > 600)
            return ValidateOptionsResult.Fail("Document:AnonymousPreviewPollRateLimitPermitLimitPerMinute must be between 1 and 600.");
        return ValidateOptionsResult.Success;
    }
}
