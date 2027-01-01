using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Tenancy.Persistence;

internal sealed record ProductReferralStream(long SequenceNo, DateTimeOffset CompleteThroughUtc);
internal sealed record ProductReferralBatchRow(string PayloadHash, DateTimeOffset ReceivedAtUtc);
internal sealed record ProductReferralEventRow(Guid SourceId, Guid UserId, Guid ParticipantId, string Kind,
    DateTimeOffset OccurredAtUtc, DateTimeOffset ReceivedAtUtc);

internal static class ProductReferralFeedSql
{
    internal static readonly SqlStatement Read = new("tenancy.product_referral_stream_read", """
        SELECT SequenceNo, CompleteThroughUtc FROM fn_tenancy_referral_feed
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND AdmissionVersion = @AdmissionVersion
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Checkpoints = new("tenancy.product_referral_stream_checkpoints", """
        SELECT AdmissionVersion, CompleteThroughUtc FROM fn_tenancy_referral_feed
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode ORDER BY AdmissionVersion
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Start = new("tenancy.product_referral_stream_start", """
        INSERT INTO fn_tenancy_referral_feed (Id, TenantId, ProductCode, AdmissionVersion, SequenceNo, CompleteThroughUtc)
        VALUES (@Id, @TenantId, @ProductCode, @AdmissionVersion, @SequenceNo, @ReceivedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Advance = new("tenancy.product_referral_stream_advance", """
        UPDATE fn_tenancy_referral_feed SET SequenceNo = @SequenceNo, CompleteThroughUtc = @ReceivedAtUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND AdmissionVersion = @AdmissionVersion
            AND SequenceNo = @PreviousSequence AND CompleteThroughUtc < @ReceivedAtUtc
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Batch = new("tenancy.product_referral_batch_read", """
        SELECT PayloadHash, ReceivedAtUtc FROM fn_tenancy_referral_batch
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND AdmissionVersion = @AdmissionVersion AND SequenceNo = @SequenceNo
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement SaveBatch = new("tenancy.product_referral_batch_record", """
        INSERT INTO fn_tenancy_referral_batch (Id, TenantId, ProductCode, AdmissionVersion, SequenceNo, ProducerKeyId, PayloadHash, ReceivedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @AdmissionVersion, @SequenceNo, @ProducerKeyId, @PayloadHash, @ReceivedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Existing = new("tenancy.product_referral_event_read", """
        SELECT SourceId, UserId, ParticipantId, Kind, OccurredAtUtc, ReceivedAtUtc
        FROM fn_tenancy_referral_event
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND SourceId = @SourceId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement SaveEvent = new("tenancy.product_referral_event_record", """
        INSERT INTO fn_tenancy_referral_event (Id, TenantId, ProductCode, AdmissionVersion, SourceId,
            UserId, ParticipantId, Kind, OccurredAtUtc, ReceivedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @AdmissionVersion, @SourceId,
            @UserId, @ParticipantId, @Kind, @OccurredAtUtc, @ReceivedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Window = new("tenancy.product_referral_event_window", """
        SELECT SourceId, UserId, ParticipantId, Kind, OccurredAtUtc, ReceivedAtUtc
        FROM fn_tenancy_referral_event
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND AdmissionVersion = @AdmissionVersion
            AND UserId = @UserId AND ParticipantId = @ParticipantId AND OccurredAtUtc >= @FromUtc AND ReceivedAtUtc <= @ThroughUtc
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement SourceVersion = new("tenancy.product_referral_event_version", """
        SELECT AdmissionVersion FROM fn_tenancy_referral_event
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND SourceId = @SourceId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
