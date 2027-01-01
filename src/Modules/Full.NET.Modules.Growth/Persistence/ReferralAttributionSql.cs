using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record ReferralSourceRow(Guid Id, Guid LinkId, DateTimeOffset ReceivedAtUtc, DateTimeOffset ExpiresAtUtc,
    Guid? ReceiverId, Guid? ParticipantId, DateTimeOffset? ConfirmedAtUtc);
internal sealed record ReferralAttributionRow(Guid Id, Guid UserId, Guid ParticipantId, Guid RegistrationId,
    DateTimeOffset RegisteredAtUtc, int Version, Guid? SourceId, int? ChannelNo, DateTimeOffset? BoundAtUtc);

/// <summary>确认及绑定必须先取得同一参与者记录的版本写入权。</summary>
internal static class ReferralAttributionSql
{
    internal static readonly SqlStatement Capture = new(
        "growth.referral_source_capture", """
        INSERT INTO fn_growth_referral_source
            (Id, TenantId, ProductCode, LinkId, ReferenceHash, SequenceKey, ReceivedAtUtc, ExpiresAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @LinkId, @ReferenceHash, @SequenceKey, @ReceivedAtUtc, @ExpiresAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ByReference = new(
        "growth.referral_source_by_reference", """
        SELECT Id, LinkId, ReceivedAtUtc, ExpiresAtUtc, ReceiverId, ParticipantId, ConfirmedAtUtc FROM fn_growth_referral_source
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ReferenceHash = @ReferenceHash
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Confirmed = new(
        "growth.referral_source_confirmed", """
        SELECT Id, LinkId, ReceivedAtUtc, ExpiresAtUtc, ReceiverId, ParticipantId, ConfirmedAtUtc FROM fn_growth_referral_source
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ParticipantId = @ParticipantId AND ReceiverId = @UserId
            AND ConfirmedAtUtc IS NOT NULL AND ExpiresAtUtc > @NowUtc
        ORDER BY ReceivedAtUtc, SequenceKey
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Confirm = new(
        "growth.referral_source_confirm", """
        UPDATE fn_growth_referral_source SET ReceiverId = @UserId, ParticipantId = @ParticipantId, ConfirmedAtUtc = @NowUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND ConfirmedAtUtc IS NULL AND ExpiresAtUtc > @NowUtc
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Own = new(
        "growth.referral_source_own", """
        SELECT Id, UserId, ParticipantId, RegistrationId, RegisteredAtUtc, Version, SourceId, ChannelNo, BoundAtUtc FROM fn_growth_referral
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ParticipantId = @ParticipantId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Open = new(
        "growth.referral_source_open", """
        INSERT INTO fn_growth_referral (Id, TenantId, ProductCode, UserId, ParticipantId, RegistrationId, RegisteredAtUtc, Version)
        VALUES (@Id, @TenantId, @ProductCode, @UserId, @ParticipantId, @RegistrationId, @RegisteredAtUtc, 1)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Claim = new(
        "growth.referral_source_claim", """
        UPDATE fn_growth_referral SET Version = Version + 1
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND UserId = @UserId AND Version = @Version AND SourceId IS NULL
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Bind = new(
        "growth.referral_source_bind", """
        UPDATE fn_growth_referral
        SET SourceId = @SourceId, LinkId = @LinkId, InviterId = @InviterId, InviterParticipantId = @InviterParticipantId,
            ChannelNo = @ChannelNo, BoundAtUtc = @NowUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND UserId = @UserId AND Version = @Version AND SourceId IS NULL
            AND EXISTS (
                SELECT 1 FROM fn_growth_referral_source s
                WHERE s.TenantId = @TenantId AND s.ProductCode = @ProductCode AND s.Id = @SourceId
                    AND s.LinkId = @LinkId AND s.ReceiverId = @UserId AND s.ParticipantId = @ParticipantId
                    AND s.ConfirmedAtUtc IS NOT NULL AND s.ExpiresAtUtc > @NowUtc
            )
            AND EXISTS (
                SELECT 1 FROM fn_growth_referral_link r
                JOIN fn_growth_promoter_application a ON a.TenantId = r.TenantId AND a.ProductCode = r.ProductCode
                    AND a.Id = r.ApplicationId AND a.UserId = r.UserId AND a.Version = r.ApprovalVersion AND a.Status = 'Approved'
                WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.Id = @LinkId
                    AND r.UserId = @InviterId AND a.ParticipantId = @InviterParticipantId AND r.ChannelNo = @ChannelNo
                    AND r.RevokedAtUtc IS NULL AND r.ExpiresAtUtc > @NowUtc AND NOT EXISTS (
                        SELECT 1 FROM fn_growth_referral_link n
                        WHERE n.TenantId = r.TenantId AND n.ProductCode = r.ProductCode AND n.ApplicationId = r.ApplicationId
                            AND n.ChannelNo = r.ChannelNo AND n.Version > r.Version
                    )
            )
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
