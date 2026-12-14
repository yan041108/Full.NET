using Full.NET.Abstractions.Results;
using Full.NET.Modules.SerialNumbers.Contracts;
using Full.NET.Modules.SerialNumbers.Domain;

namespace Full.NET.Modules.SerialNumbers.Features.ManageHostSerialRules;

/// <summary>
/// 使用受限 Pattern 生成无副作用预览；本服务不依赖数据库或计数器。
/// </summary>
internal sealed class SerialNumberPreviewService
{
    /// <summary>用请求中的样例参数渲染模板并计算重置桶，不检查实际序号余额。</summary>
    /// <param name="request">预览模板、作用域、样例序号和基准时间。</param>
    /// <returns>渲染样例及其重置桶；模板或样例参数无效时返回验证失败。</returns>
    /// <exception cref="ArgumentNullException">预览请求为空。</exception>
    public Result<SerialNumberPreviewResponse> Preview(
        PreviewSerialNumberRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var parsed = SerialNumberPattern.Parse(request.Pattern, request.Scope);
        if (!parsed.IsSuccess)
        {
            return Result<SerialNumberPreviewResponse>.Failure(parsed.Error!);
        }

        try
        {
            var resetBucket = SerialNumberResetBucket.Create(
                request.ResetInterval,
                request.AtUtc);
            return Result<SerialNumberPreviewResponse>.Success(
                new SerialNumberPreviewResponse(
                    parsed.Value!.Format(
                        request.AtUtc,
                        request.TenantIdentifier,
                        request.SequenceValue),
                    resetBucket,
                    request.SequenceValue));
        }
        catch (ArgumentException)
        {
            return Result<SerialNumberPreviewResponse>.Failure(new Error(
                SerialNumberErrorCodes.PatternInvalid,
                "The serial number preview is invalid.",
                ErrorType.Validation));
        }
    }
}
