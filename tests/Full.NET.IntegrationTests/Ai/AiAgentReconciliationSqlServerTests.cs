using Full.NET.Data.Abstractions;

namespace Full.NET.IntegrationTests.Ai;

/// <summary>SQL Server 人工对账的真实 HTTP、条件写入及账本语义。</summary>
[TestClass]
public sealed class AiAgentReconciliationSqlServerTests
{
    [TestMethod]
    public async Task Reconciliation_preserves_original_ledger_and_immutable_evidence_async()
    {
        await AiAgentReconciliationAssertions.VerifyAsync(DatabaseProvider.SqlServer, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync());
    }
}
