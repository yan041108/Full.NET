using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record ReferralReviewRow(string Status, Guid? FlaggedById, string? Reason,
    DateTimeOffset? FlaggedAtUtc, Guid? ReviewerId, string? Note, DateTimeOffset? ReviewedAtUtc);

internal sealed record ReferralAppealRow(Guid Id, Guid BindingId, Guid UserId, string Reason,
    DateTimeOffset CreatedAtUtc, string Status, Guid? ReviewerId, string? Note, DateTimeOffset? ReviewedAtUtc,
    int InviterEntitled, int RecipientEntitled);

internal static class ReferralCaseSql
{
    private const string AppealColumns = """
        Id, BindingId, UserId, Reason, CreatedAtUtc, Status, ReviewerId, Note, ReviewedAtUtc, InviterEntitled, RecipientEntitled
        """;


    internal static readonly SqlStatement SealedProof = new("growth.referral_appeal_sealed_proof", """
        SELECT EvidenceJson FROM fn_growth_referral_observation
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Review = new("growth.referral_review_find", """
        SELECT Status, FlaggedById, Reason, FlaggedAtUtc, ReviewerId, Note, ReviewedAtUtc
        FROM fn_growth_referral_review WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Flag = new("growth.referral_review_flag", """
        INSERT INTO fn_growth_referral_review (Id, TenantId, ProductCode, Status, FlaggedById, Reason, FlaggedAtUtc)
        SELECT c.Id, c.TenantId, c.ProductCode, 'Pending', @ActorId, @Reason, @Now FROM fn_growth_referral_commitment c
        WHERE c.TenantId = @TenantId AND c.ProductCode = @ProductCode AND c.Id = @Id
            AND c.InviterId <> @ActorId AND c.RecipientId <> @ActorId AND NOT EXISTS (
                SELECT 1 FROM fn_growth_referral_dispatch d
                WHERE d.TenantId = @TenantId AND d.ProductCode = @ProductCode AND d.Id = c.Id)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Automatic = new("growth.referral_review_automatic", """
        INSERT INTO fn_growth_referral_review (Id, TenantId, ProductCode, Status)
        VALUES (@Id, @TenantId, @ProductCode, 'Automatic')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement DecideReview = new("growth.referral_review_decide", """
        UPDATE fn_growth_referral_review SET Status = @Status, ReviewerId = @ReviewerId, Note = @Note, ReviewedAtUtc = @Now
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Status = 'Pending'
            AND (FlaggedById IS NULL OR FlaggedById <> @ReviewerId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement AppealByBinding = new("growth.referral_appeal_find_binding",
        "SELECT " + AppealColumns + """
         FROM fn_growth_referral_appeal WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND BindingId = @BindingId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement AppealById = new("growth.referral_appeal_find",
        "SELECT " + AppealColumns + """
         FROM fn_growth_referral_appeal WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private const string ArchiveAppeals = """
        SELECT a.Id FROM fn_growth_referral_appeal a INNER JOIN fn_growth_referral_commitment c
            ON c.TenantId = a.TenantId AND c.ProductCode = a.ProductCode AND c.Id = a.BindingId
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND c.ProgramId = @ProgramId
            AND a.Status IN ('Pending', 'Approved') AND (@AfterId IS NULL OR a.Id > @AfterId)
        ORDER BY a.Id
        """;

    internal static readonly SqlStatement ArchiveFetch = new("growth.referral_appeal_archive_fetch",
        ArchiveAppeals + " OFFSET 0 ROWS FETCH NEXT 100 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement ArchiveLimit = new("growth.referral_appeal_archive_limit", ArchiveAppeals + " LIMIT 100", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement CreateAppeal = new("growth.referral_appeal_create", """
        INSERT INTO fn_growth_referral_appeal (Id, TenantId, ProductCode, BindingId, UserId, Reason,
            CreatedAtUtc, Status, InviterEntitled, RecipientEntitled)
        VALUES (@Id, @TenantId, @ProductCode, @BindingId, @UserId, @Reason, @Now, 'Pending', 0, 0)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement DecideAppeal = new("growth.referral_appeal_decide", """
        UPDATE fn_growth_referral_appeal SET Status = @Status, ReviewerId = @ReviewerId, Note = @Note,
            ReviewedAtUtc = @Now, InviterEntitled = @InviterEntitled, RecipientEntitled = @RecipientEntitled, EvidenceJson = @EvidenceJson
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
            AND Status = 'Pending' AND UserId <> @ReviewerId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
