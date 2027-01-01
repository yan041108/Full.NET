using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Data.Dapper.Outbox;
using Full.NET.Messaging.Abstractions;
using NSubstitute;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.Data;

/// <summary>
/// 验证按事件流所有权路由 Outbox 写入的路由器。
/// </summary>
[TestClass]
public sealed class DapperRoutedOutboxWriterTests
{
    private static readonly Guid SampleTenantId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");

    private const string LegacyStream = "legacy.stream.changed";
    private const string CdcStream = "fullnet.organization.unit.changed";
    private const string UnknownStream = "unknown.stream.happened";

    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public async Task Distributed_routes_reject_nonlegacy_owners_and_shadow_capture_before_writing(DatabaseProvider provider)
    {
        var counters = new OutboxCallCounters();
        var c = CreateRoutedCollaborators(counters);
        var database = Options.Create(new DatabaseOptions { Provider = provider });
        var capture = new DapperShadowCaptureWriter(Substitute.For<ICommandExecutor>(), Substitute.For<IClock>(),
            Options.Create(new ShadowCaptureOptions { Enabled = true, EventType = UnknownStream, SchemaVersion = 1 }));
        var payload = new SamplePayload(1, "blocked");
        var metadata = IntegrationEventMetadata.Create("partition", "producer");
        foreach (var owner in new[] { EventDeliveryOwner.CdcKafka, EventDeliveryOwner.ShadowCdc, EventDeliveryOwner.LegacyPolling })
        {
            c.Resolver.ResolveDeliveryOwner(UnknownStream, 1, null).Returns(owner);
            var writer = new DapperRoutedOutboxWriter(c.Legacy, c.Append, c.Resolver, c.Gate,
                owner == EventDeliveryOwner.LegacyPolling ? capture : DisabledCapture(), database);
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => writer.AddAsync(UnknownStream, 1, payload));
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => writer.AddAsync(UnknownStream, 1, payload, metadata));
        }
        Assert.AreEqual(0, counters.LegacyPlainCalls + counters.LegacyMetadataCalls + counters.AppendPlainCalls + counters.AppendMetadataCalls);
    }

    [TestMethod]
    public async Task Locked_owner_is_forwarded_without_a_second_authority_read()
    {
        var counters = new OutboxCallCounters();
        var c = CreateRoutedCollaborators(counters);
        c.Gate.AcquireProducerAsync(UnknownStream, 1, Arg.Any<CancellationToken>()).Returns(EventDeliveryOwner.CdcKafka);
        c.Resolver.ResolveDeliveryOwner(UnknownStream, 1, EventDeliveryOwner.CdcKafka).Returns(EventDeliveryOwner.CdcKafka);
        var routed = new DapperRoutedOutboxWriter(c.Legacy, c.Append, c.Resolver, c.Gate, DisabledCapture(), Options.Create(new DatabaseOptions()));

        await routed.AddAsync(UnknownStream, 1, new SamplePayload(1, "locked"),
            IntegrationEventMetadata.Create("partition", "producer"));

        Assert.AreEqual(1, counters.AppendMetadataCalls);
        Assert.AreEqual(0, counters.LegacyPlainCalls);
        await c.Resolver.DidNotReceiveWithAnyArgs().GetDeliveryOwnerAsync(default!, default, default);
        c.Resolver.Received(1).ResolveDeliveryOwner(UnknownStream, 1, EventDeliveryOwner.CdcKafka);
    }


    [TestMethod]
    public async Task AddAsync_without_metadata_routes_to_legacy_writer_for_legacy_owner()
    {
        var counters = new OutboxCallCounters();
        var c = CreateRoutedCollaborators(
            counters,
            legacyOwners: [LegacyStream]);

        var routed = new DapperRoutedOutboxWriter(c.Legacy, c.Append, c.Resolver, c.Gate, DisabledCapture(), Options.Create(new DatabaseOptions()));
        var payload = new SamplePayload(42, "hello");

        await routed.AddAsync(
            LegacyStream,
            1,
            payload,
            CancellationToken.None);

        Assert.AreEqual(1, counters.LegacyPlainCalls);
        Assert.AreEqual(0, counters.LegacyMetadataCalls);
        Assert.AreEqual(0, counters.AppendPlainCalls);
        Assert.AreEqual(0, counters.AppendMetadataCalls);
    }

    [TestMethod]
    public async Task
        AddAsync_with_metadata_routes_to_append_only_writer_for_cdc_kafka_owner()
    {
        var metadata = IntegrationEventMetadata.Create(
            partitionKey: SampleTenantId.ToString("D"),
            producer: "fullnet.organization");
        var counters = new OutboxCallCounters();
        var c = CreateRoutedCollaborators(
            counters,
            cdcOwners: [CdcStream]);

        var routed = new DapperRoutedOutboxWriter(c.Legacy, c.Append, c.Resolver, c.Gate, DisabledCapture(), Options.Create(new DatabaseOptions()));
        var payload = new SamplePayload(7, "org-unit-42");

        await routed.AddAsync(
            CdcStream,
            1,
            payload,
            metadata,
            CancellationToken.None);

        Assert.AreEqual(0, counters.LegacyPlainCalls);
        Assert.AreEqual(0, counters.LegacyMetadataCalls);
        Assert.AreEqual(0, counters.AppendPlainCalls);
        Assert.AreEqual(1, counters.AppendMetadataCalls);
    }

    [TestMethod]
    public async Task Unknown_stream_falls_back_to_directory_default_owner_and_writes_legacy()
    {
        var counters = new OutboxCallCounters();
        var c = CreateRoutedCollaborators(counters);

        var routed = new DapperRoutedOutboxWriter(c.Legacy, c.Append, c.Resolver, c.Gate, DisabledCapture(), Options.Create(new DatabaseOptions()));
        var payload = new SamplePayload(1, "unregistered-event");

        await routed.AddAsync(
            UnknownStream,
            2,
            payload,
            CancellationToken.None);

        Assert.AreEqual(1, counters.LegacyPlainCalls);
        Assert.AreEqual(0, counters.LegacyMetadataCalls);
        Assert.AreEqual(0, counters.AppendPlainCalls);
        Assert.AreEqual(0, counters.AppendMetadataCalls);
    }

    [TestMethod]
    public async Task Cdc_kafka_owner_without_metadata_throws_fail_closed()
    {
        var counters = new OutboxCallCounters();
        var c = CreateRoutedCollaborators(
            counters,
            cdcOwners: [CdcStream]);

        var routed = new DapperRoutedOutboxWriter(c.Legacy, c.Append, c.Resolver, c.Gate, DisabledCapture(), Options.Create(new DatabaseOptions()));
        var payload = new SamplePayload(3, "must-fail");

        try
        {
            await routed.AddAsync(
                CdcStream,
                1,
                payload,
                CancellationToken.None);
            Assert.Fail("Expected exception not thrown.");
        }
        catch (InvalidOperationException ex)
        {
            StringAssert.Contains(
                ex.Message,
                IntegrationEventFailureCodes.OutboxEventMetadataMissing);
        }
        Assert.AreEqual(0, counters.LegacyPlainCalls);
        Assert.AreEqual(0, counters.LegacyMetadataCalls);
        Assert.AreEqual(0, counters.AppendPlainCalls);
        Assert.AreEqual(0, counters.AppendMetadataCalls);
    }

    [TestMethod]
    public async Task Single_call_writes_exactly_one_outbox_table()
    {
        var metadata = IntegrationEventMetadata.Create(
            partitionKey: SampleTenantId.ToString("D"),
            producer: "fullnet.organization");
        var counters = new OutboxCallCounters();
        var c = CreateRoutedCollaborators(
            counters,
            legacyOwners: [LegacyStream],
            cdcOwners: [CdcStream]);

        var routed = new DapperRoutedOutboxWriter(c.Legacy, c.Append, c.Resolver, c.Gate, DisabledCapture(), Options.Create(new DatabaseOptions()));
        var payload = new SamplePayload(11, "both-registered-separately");

        await routed.AddAsync(
            LegacyStream,
            1,
            payload,
            CancellationToken.None);
        await routed.AddAsync(
            CdcStream,
            1,
            payload,
            metadata,
            CancellationToken.None);

        Assert.AreEqual(1, counters.LegacyPlainCalls);
        Assert.AreEqual(0, counters.LegacyMetadataCalls);
        Assert.AreEqual(0, counters.AppendPlainCalls);
        Assert.AreEqual(1, counters.AppendMetadataCalls);
    }

    private static DapperShadowCaptureWriter DisabledCapture() => new(Substitute.For<ICommandExecutor>(),
        Substitute.For<IClock>(), Options.Create(new ShadowCaptureOptions()));

    private sealed class OutboxCallCounters
    {
        public int LegacyPlainCalls;
        public int LegacyMetadataCalls;
        public int AppendPlainCalls;
        public int AppendMetadataCalls;
    }

    private sealed record Collaborators(
        DapperOutboxWriter Legacy,
        DapperAppendOnlyOutboxWriter Append,
        IEffectiveEventDeliveryOwnerResolver Resolver,
        IEventStreamOwnershipGate Gate);

    private static Collaborators CreateRoutedCollaborators(
        OutboxCallCounters counters,
        string[]? legacyOwners = null,
        string[]? cdcOwners = null)
    {
        ArgumentNullException.ThrowIfNull(counters);

        var resolver = Substitute.For<IEffectiveEventDeliveryOwnerResolver>();
        var gate = Substitute.For<IEventStreamOwnershipGate>();
        gate.AcquireProducerAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns((EventDeliveryOwner?)null);
        foreach (var stream in legacyOwners ?? Array.Empty<string>())
        {
            resolver
                .ResolveDeliveryOwner(stream, Arg.Any<int>(), Arg.Any<EventDeliveryOwner?>())
                .Returns(EventDeliveryOwner.LegacyPolling);
        }
        foreach (var stream in cdcOwners ?? Array.Empty<string>())
        {
            resolver
                .ResolveDeliveryOwner(stream, Arg.Any<int>(), Arg.Any<EventDeliveryOwner?>())
                .Returns(EventDeliveryOwner.CdcKafka);
        }
        resolver
            .ResolveDeliveryOwner(
                Arg.Is<string>(s =>
                    (legacyOwners == null || !legacyOwners.Contains(s))
                    && (cdcOwners == null || !cdcOwners.Contains(s))),
                Arg.Any<int>(),
                Arg.Any<EventDeliveryOwner?>())
            .Returns(EventDeliveryOwner.LegacyPolling);

        var idGen = Substitute.For<IIdGenerator>();
        idGen.NewId().Returns(Guid.NewGuid());
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(DateTimeOffset.UtcNow);
        var tenant = Substitute.For<ICurrentTenant>();
        tenant.Id.Returns(SampleTenantId);
        var serializer = Substitute.For<IIntegrationEventSerializer>();
        serializer.ContentType.Returns("application/json");
        serializer
            .Serialize(Arg.Any<object>())
            .Returns(new byte[] { 1, 2, 3 });
        var commandExecutor = Substitute.For<ICommandExecutor>();
        commandExecutor
            .ExecuteAsync(Arg.Any<SqlStatement>(), Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(1);

        var legacy = Substitute.For<DapperOutboxWriter>(
            commandExecutor, serializer, idGen, tenant, clock);
        var append = Substitute.For<DapperAppendOnlyOutboxWriter>(
            commandExecutor, serializer, idGen, tenant, clock);

        legacy.When(x => x.AddAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>()))
            .Do(_ => counters.LegacyPlainCalls++);
        legacy.When(x => x.AddAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<object>(),
                Arg.Any<IntegrationEventMetadata>(),
                Arg.Any<CancellationToken>()))
            .Do(_ => counters.LegacyMetadataCalls++);
        append.When(x => x.AddAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>()))
            .Do(_ => counters.AppendPlainCalls++);
        append.When(x => x.AddAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<object>(),
                Arg.Any<IntegrationEventMetadata>(),
                Arg.Any<CancellationToken>()))
            .Do(_ => counters.AppendMetadataCalls++);

        return new Collaborators(legacy, append, resolver, gate);
    }

    internal sealed record SamplePayload(int Id, string Name);
}
