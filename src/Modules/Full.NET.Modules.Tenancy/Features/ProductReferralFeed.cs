using System.Security.Cryptography;
using System.Text.Json;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Persistence;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Tenancy.Features;

internal sealed record ProductReferralEventInput(Guid SourceId, Guid UserId, Guid ParticipantId, string Kind, DateTimeOffset OccurredAtUtc);
internal sealed record ProductReferralBatch(int AdmissionVersion, long SequenceNo, ProductReferralEventInput[] Events);
internal sealed record ProductReferralAccepted(int AdmissionVersion, long SequenceNo, DateTimeOffset CompleteThroughUtc);

/// <summary>产品生产者的连续批次记录与事实同事务保存。只把已提交的接收时间交给增长模块作水位。</summary>
internal sealed class ProductReferralFeed(ICurrentTenant tenant, IConfiguration configuration, IProductAdmission products, IClock clock,
    IIdGenerator ids, IQueryExecutor query, ICommandExecutor commands, ICommandTransaction transaction) : IProductReferralFeed
{
    internal const string AppendPermission = "tenancy.product_referral_feeds.append";

    private IEnumerable<IConfigurationSection> Registrations(string productCode) => configuration
        .GetSection("FullNet:Tenancy:ReferralProducers").GetChildren()
        .Where(entry => tenant.IsAvailable && tenant.Id is Guid scope
            && Guid.TryParse(entry["TenantId"], out var owner) && owner == scope && entry["ProductCode"] == productCode);

    public bool IsManaged(string productCode) => Registrations(productCode).Any();

    /// <summary>Host 发布凭据只能由部署配置绑定一个租户产品版本，调用方不能指定目标租户。</summary>
    internal Guid? ResolveHostPublisher(string product, int version, Guid key)
    {
        if (!tenant.IsHost || key == Guid.Empty)
            return null;
        var entries = configuration.GetSection("FullNet:Tenancy:ReferralProducers").GetChildren()
            .Where(entry => Guid.TryParse(entry["ApiKeyId"], out var registeredKey) && registeredKey == key).Take(2).ToArray();
        return entries is [var entry] && entry["ProductCode"] == product
            && int.TryParse(entry["AdmissionVersion"], out var admittedVersion) && version == admittedVersion
            && Guid.TryParse(entry["TenantId"], out var owner) && owner != Guid.Empty ? owner : null;
    }

    private ProductAdmission? Scope(string product, int version, Guid key)
    {
        if (key == Guid.Empty)
            return null;
        var bindings = Registrations(product).Where(entry =>
            int.TryParse(entry["AdmissionVersion"], out var configuredVersion) && configuredVersion == version).Take(2).ToArray();
        if (bindings is not [var binding] || !Guid.TryParse(binding["ApiKeyId"], out var registeredKey) || registeredKey != key)
            return null;
        var scopes = products.MaintenanceScopes().Where(scope => scope.TenantId == tenant.Id
            && scope.ProductCode == product && scope.Version >= version).Take(2).ToArray();
        return scopes is [var match] ? match : null;
    }

    private static bool Milestone(string? text, out ProductReferralMilestoneKind kind) =>
        Enum.TryParse(text, out kind) && Enum.IsDefined(kind) && text == kind.ToString();

    private static bool Risk(string? kind) =>
        kind is "IdentityConflict" or "MutualReferral" or "ActivityAnomaly" or "SharedNetwork";

    private static Dictionary<string, object?> Args(string product, params (string Key, object? Value)[] parameters)
    {
        var args = new Dictionary<string, object?>(StringComparer.Ordinal) { ["ProductCode"] = product };
        foreach (var (key, value) in parameters)
            args.Add(key, value);
        return args;
    }

    private static DateTimeOffset Utc(DateTimeOffset at) =>
        new(at.UtcTicks - at.UtcTicks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);

    private static Result<ProductReferralAccepted> Conflict() => Result<ProductReferralAccepted>.Failure(new(
        "tenancy.product_referral_feed.conflict", "Product referral sequence or source fact conflicts.", ErrorType.Conflict));

    internal async Task<Result<ProductReferralAccepted>> AppendAsync(string product, Guid producerKey, ProductReferralBatch batch,
        CancellationToken token)
    {
        if (batch.AdmissionVersion < 1 || batch.SequenceNo is < 1 or > 9_007_199_254_740_991 || batch.Events is not { Length: <= 100 }
            || batch.Events.Any(fact => fact is null || fact.SourceId == Guid.Empty || fact.UserId == Guid.Empty || fact.ParticipantId == Guid.Empty
                || (!Milestone(fact.Kind, out _) && !Risk(fact.Kind)) || fact.OccurredAtUtc == default)
            || batch.Events.Select(fact => fact.SourceId).Distinct().Count() != batch.Events.Length)
            return Result<ProductReferralAccepted>.Failure(new("tenancy.product_referral_feed.invalid", "Invalid product referral batch.", ErrorType.Validation));

        if (Scope(product, batch.AdmissionVersion, producerKey) is not { } admitted || batch.Events.Any(fact => !admitted.Users.Contains(fact.UserId)))
            return Result<ProductReferralAccepted>.Failure(new("tenancy.product_referral_feed.denied", "Product referral producer denied.", ErrorType.Forbidden));

        var normalized = batch with { Events = batch.Events.OrderBy(fact => fact.SourceId)
            .Select(fact => fact with { OccurredAtUtc = Utc(fact.OccurredAtUtc) }).ToArray() };
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(normalized, ProductReferralFeedJson.Default.ProductReferralBatch)));
        Task<ProductReferralBatchRow?> FindAsync(CancellationToken ct) => query.QuerySingleOrDefaultAsync<ProductReferralBatchRow>(
            ProductReferralFeedSql.Batch, Args(product, ("AdmissionVersion", batch.AdmissionVersion), ("SequenceNo", batch.SequenceNo)), ct);
        Result<ProductReferralAccepted> Success(DateTimeOffset at) =>
            Result<ProductReferralAccepted>.Success(new(batch.AdmissionVersion, batch.SequenceNo, at));

        try
        {
            return await transaction.ExecuteResultAsync(async ct =>
            {
                if (await FindAsync(ct).ConfigureAwait(false) is { } prior)
                    return prior.PayloadHash == fingerprint ? Success(prior.ReceivedAtUtc) : Conflict();
                var args = Args(product, ("AdmissionVersion", batch.AdmissionVersion));
                var stream = await query.QuerySingleOrDefaultAsync<ProductReferralStream>(ProductReferralFeedSql.Read, args, ct).ConfigureAwait(false);
                var previous = stream?.SequenceNo ?? 0;
                var now = Utc(clock.UtcNow);
                if (batch.SequenceNo - 1 != previous || stream?.CompleteThroughUtc >= now
                    || normalized.Events.Any(fact => fact.OccurredAtUtc > now))
                    return Conflict();

                args.Add("SequenceNo", batch.SequenceNo);
                args.Add("ReceivedAtUtc", now);
                args.Add(stream is null ? "Id" : "PreviousSequence", stream is null ? (object)ids.NewId() : previous);
                if (await commands.ExecuteAsync(stream is null ? ProductReferralFeedSql.Start : ProductReferralFeedSql.Advance, args, ct)
                    .ConfigureAwait(false) != 1)
                    return Conflict();
                foreach (var fact in normalized.Events)
                {
                    var sourceKey = Args(product, ("SourceId", fact.SourceId));
                    var existing = await query.QuerySingleOrDefaultAsync<ProductReferralEventRow>(
                        ProductReferralFeedSql.Existing, sourceKey, ct).ConfigureAwait(false);
                    if (existing is not null)
                    {
                        var originalVersion = await query.QuerySingleOrDefaultAsync<int>(
                            ProductReferralFeedSql.SourceVersion, sourceKey, ct).ConfigureAwait(false);
                        if (originalVersion != batch.AdmissionVersion || existing.UserId != fact.UserId || existing.ParticipantId != fact.ParticipantId
                            || existing.Kind != fact.Kind || existing.OccurredAtUtc != fact.OccurredAtUtc)
                            return Conflict();
                        continue;
                    }
                    if (await commands.ExecuteAsync(ProductReferralFeedSql.SaveEvent, Args(product, ("Id", ids.NewId()),
                        ("AdmissionVersion", batch.AdmissionVersion), ("SourceId", fact.SourceId), ("UserId", fact.UserId),
                        ("ParticipantId", fact.ParticipantId), ("Kind", fact.Kind), ("OccurredAtUtc", fact.OccurredAtUtc), ("ReceivedAtUtc", now)),
                        ct).ConfigureAwait(false) != 1)
                        return Conflict();
                }

                if (Scope(product, batch.AdmissionVersion, producerKey) is not { } latest
                    || normalized.Events.Any(fact => !latest.Users.Contains(fact.UserId))
                    || await commands.ExecuteAsync(ProductReferralFeedSql.SaveBatch, Args(product, ("Id", ids.NewId()),
                        ("AdmissionVersion", batch.AdmissionVersion), ("SequenceNo", batch.SequenceNo), ("ProducerKeyId", producerKey),
                        ("PayloadHash", fingerprint), ("ReceivedAtUtc", now)), ct).ConfigureAwait(false) != 1)
                    return Conflict();
                return Success(now);
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            var prior = await FindAsync(token).ConfigureAwait(false);
            return prior?.PayloadHash == fingerprint ? Success(prior.ReceivedAtUtc) : Conflict();
        }
    }

    public async Task<IReadOnlyList<ProductReferralCheckpoint>> CheckpointsAsync(string productCode, CancellationToken token) =>
        IsManaged(productCode)
            ? await query.QueryAsync<ProductReferralCheckpoint>(ProductReferralFeedSql.Checkpoints, Args(productCode), token).ConfigureAwait(false)
            : [];

    public async Task<ProductReferralWindow> WindowAsync(string productCode, int admissionVersion, Guid userId, Guid participantId,
        DateTimeOffset fromUtc, DateTimeOffset throughUtc, CancellationToken token)
    {
        if (!IsManaged(productCode))
            return new([], []);
        var rows = await query.QueryAsync<ProductReferralEventRow>(ProductReferralFeedSql.Window, Args(productCode,
            ("AdmissionVersion", admissionVersion), ("UserId", userId), ("ParticipantId", participantId), ("FromUtc", fromUtc), ("ThroughUtc", throughUtc)),
            token).ConfigureAwait(false);
        var milestones = new List<ProductReferralMilestone>();
        var risks = new List<ProductReferralRisk>();
        foreach (var row in rows)
        {
            if (Milestone(row.Kind, out var kind))
                milestones.Add(new(row.SourceId, row.UserId, row.ParticipantId, kind, row.OccurredAtUtc, row.ReceivedAtUtc));
            else if (Risk(row.Kind))
                risks.Add(new(row.SourceId, row.Kind, row.OccurredAtUtc, row.ReceivedAtUtc));
        }
        return new(milestones, risks);
    }
}
