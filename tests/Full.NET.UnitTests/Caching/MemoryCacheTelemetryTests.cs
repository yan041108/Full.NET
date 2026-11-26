using System.Diagnostics.Metrics;
using Full.NET.Caching.Fusion;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.UnitTests.Caching;

/// <summary>验证专属缓存的指标与宿主隔离，不把条目权重解释为字节。</summary>
[TestClass]
[DoNotParallelize]
public sealed class MemoryCacheTelemetryTests
{
    [TestMethod]
    public void Metrics_report_hits_misses_entries_and_weight_for_one_host()
    {
        using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        using var otherServices = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var factory = services.GetRequiredService<IMeterFactory>();
        using var cache = new FusionCacheMemoryStore(8, factory);
        using var otherCache = new FusionCacheMemoryStore(8, otherServices.GetRequiredService<IMeterFactory>());
        var readings = new Dictionary<string, long>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, current) =>
        {
            if (instrument.Meter.Name == "Microsoft.Extensions.Caching.Memory.MemoryCache"
                && ReferenceEquals(instrument.Meter.Scope, factory))
                current.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            var result = string.Empty;
            foreach (var tag in tags)
                if (tag.Key == "dotnet.cache.request.result") result = ":" + tag.Value;
            readings[instrument.Name + result] = value;
        });
        listener.Start();
        using (var entry = cache.CreateEntry("payload")) entry.Value = 42;
        using (var entry = otherCache.CreateEntry("other")) entry.Value = 99;
        Assert.IsTrue(cache.TryGetValue("payload", out _));
        Assert.IsFalse(cache.TryGetValue("missing", out _));
        Assert.IsTrue(otherCache.TryGetValue("other", out _));
        listener.RecordObservableInstruments();
        Assert.AreEqual(1L, readings["dotnet.cache.requests:hit"]);
        Assert.AreEqual(1L, readings["dotnet.cache.requests:miss"]);
        Assert.AreEqual(1L, readings["dotnet.cache.entries"]);
        Assert.AreEqual(1L, readings["dotnet.cache.estimated_size"]);
        cache.Remove("payload");
        listener.RecordObservableInstruments();
        Assert.AreEqual(0L, readings["dotnet.cache.entries"]);
        Assert.AreEqual(0L, readings["dotnet.cache.estimated_size"]);
    }
}
