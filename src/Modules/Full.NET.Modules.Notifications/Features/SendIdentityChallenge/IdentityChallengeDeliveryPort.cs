using System.Net.Mail;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Domain;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Microsoft.Extensions.Options;
using Full.NET.Localization;
using System.Globalization;

namespace Full.NET.Modules.Notifications.Features.SendIdentityChallenge;

/// <summary>通过已发布的 Host SMTP 配置投递 Identity 账号挑战邮件。</summary>
/// <remarks>精确结果入口区分受理、拒绝和未知；邮件受理不代表送达或邮箱已验证。</remarks>
internal sealed class IdentityChallengeDeliveryPort(
    IQueryExecutor queryExecutor,
    IEnumerable<INotificationProviderAdapter> providerAdapters,
    IOptions<DatabaseOptions> databaseOptions,
    IClock clock) : IIdentityChallengeDeliveryOutcomePort
{
    private const string SmtpProviderTypeKey = "email.smtp";

    /// <inheritdoc/>
    /// <remarks>此兼容入口将拒绝和未知两种结果都映射为失败；需要区分时使用精确结果入口。</remarks>
    public async Task<Result<bool>> SendAsync(
        IdentityChallengeDeliveryIntent intent,
        CancellationToken cancellationToken = default)
    {
        var outcome = await SendWithOutcomeAsync(intent, cancellationToken).ConfigureAwait(false);
        return outcome == IdentityChallengeDeliveryOutcome.Accepted
            ? Result<bool>.Success(true) : Result<bool>.Failure(DeliveryFailed());
    }

    /// <inheritdoc/>
    public async Task<IdentityChallengeDeliveryOutcome> SendWithOutcomeAsync(
        IdentityChallengeDeliveryIntent intent,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (intent is null)
        {
            return IdentityChallengeDeliveryOutcome.Rejected;
        }

        // 用途属于封闭契约；未知数值不能退化为注册邮件，也不能触发配置读取或外发。
        var purposeSubject = intent.Purpose switch
        {
            IdentityAccountChallengePurpose.RegistrationEmailVerification => "Full.NET registration verification",
            IdentityAccountChallengePurpose.PasswordRecovery => "Full.NET password recovery",
            IdentityAccountChallengePurpose.InvitationEmailVerification => "Full.NET invitation verification",
            _ => null,
        };
        if (purposeSubject is null || !IsValidIntent(intent) || intent.ExpiresAtUtc <= clock.UtcNow)
        {
            return IdentityChallengeDeliveryOutcome.Rejected;
        }

        var statement = SqlStatementSelector.SelectReference(databaseOptions.Value.Provider,
            IdentityChallengeDeliverySql.FindFirstHostSmtpProfileVersionSqlServer,
            IdentityChallengeDeliverySql.FindFirstHostSmtpProfileVersionMySql,
            distributedReference: IdentityChallengeDeliverySql.FindFirstHostSmtpProfileVersionMySql);
        var profileVersion = await queryExecutor.QuerySingleOrDefaultAsync<NotificationProviderProfileVersionRecord>(
                statement,
                NotificationPlatformSqlParameters.Create(),
                cancellationToken)
            .ConfigureAwait(false);
        if (profileVersion is null)
        {
            return IdentityChallengeDeliveryOutcome.Rejected;
        }

        var adapter = providerAdapters.SingleOrDefault(item =>
            string.Equals(item.Descriptor.ProviderTypeKey, SmtpProviderTypeKey, StringComparison.Ordinal)
            && string.Equals(item.RecipientEndpointKindKey, "email", StringComparison.Ordinal));
        if (adapter is not SmtpNotificationProviderAdapter smtpAdapter)
        {
            return IdentityChallengeDeliveryOutcome.Rejected;
        }

        var english = intent.LocaleTag == LocaleCatalog.English;
        var subject = (intent.Purpose, english) switch
        {
            (IdentityAccountChallengePurpose.PasswordRecovery, true) => "Full.NET password recovery",
            (IdentityAccountChallengePurpose.PasswordRecovery, false) => "Full.NET 找回密码",
            (IdentityAccountChallengePurpose.InvitationEmailVerification, true) => "Full.NET invitation verification",
            (IdentityAccountChallengePurpose.InvitationEmailVerification, false) => "Full.NET 邀请验证",
            (_, true) => "Full.NET registration verification",
            _ => "Full.NET 注册验证",
        };
        // 时刻使用确定的 UTC 表示，展示语言不改变验证码、用途或有效期的业务语义。
        var expires = intent.ExpiresAtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);
        var body = english
            ? $"Your verification code is {intent.Credential}. Valid until {expires}. If you did not request this, ignore this message."
            : $"您的验证码为 {intent.Credential}，请在 {expires} 前使用。若非本人操作，请忽略此邮件。";
        var request = new NotificationProviderRequest(
            profileVersion.Id,
            "email",
            intent.NormalizedEmail,
            profileVersion.NonSecretConfigJson,
            profileVersion.SecretReference,
            subject,
            body,
            intent.IdempotencyKey,
            []);
        // 配置查询可能跨过有效期；进入提供程序前再次检查，已经开始的 SMTP 调用不因过期强行中断。
        cancellationToken.ThrowIfCancellationRequested();
        if (intent.ExpiresAtUtc <= clock.UtcNow)
        {
            return IdentityChallengeDeliveryOutcome.Rejected;
        }

        var result = await smtpAdapter.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return result.Accepted
            ? IdentityChallengeDeliveryOutcome.Accepted
            : result.ResultCategory == NotificationDeliveryRetry.Unknown
                ? IdentityChallengeDeliveryOutcome.Unknown : IdentityChallengeDeliveryOutcome.Rejected;
    }

    private static bool IsValidIntent(IdentityChallengeDeliveryIntent intent) =>
        intent.ChallengeId != Guid.Empty
        && IsSafeRequiredText(intent.Credential)
        && IsSafeRequiredText(intent.IdempotencyKey)
        && IsSafeRequiredText(intent.NormalizedEmail)
        // 受信调用方的规范化不能替代投递边界约束；拒绝显示名、注释、批量地址和首尾空白。
        && MailAddress.TryCreate(intent.NormalizedEmail, out var address)
        && string.Equals(address.Address, intent.NormalizedEmail, StringComparison.Ordinal);

    private static bool IsSafeRequiredText(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);

    private static Error DeliveryFailed() => new(
        IdentityErrorCodes.AccountChallengeDeliveryFailed,
        "The identity challenge message could not be delivered.",
        ErrorType.BusinessRule);
}
