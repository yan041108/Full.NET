using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Growth;

namespace Full.NET.IntegrationTests.NativeAot;

/// <summary>原生 Worker 在独立进程中按原绑定消费分次发放、风控驳回与最终核销消息。</summary>
[TestClass]
[DoNotParallelize]
public sealed class NativeWorkerReferralInstallmentE2ETests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Native_worker_restarts_and_settles_only_the_original_referral_reservation(DatabaseProvider provider)
    {
        if (!NativeWorkerArtifactLocator.TryResolve(out var worker, out var reason))
            Assert.Inconclusive(reason ?? "缺少 Worker Linux Native AOT 发布产物。");

        await ReferralInstallmentTests.VerifyAsync(provider, worker);
    }
}
