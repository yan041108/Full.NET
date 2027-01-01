using Full.NET.Data.Abstractions;

namespace Full.NET.IntegrationTests.Ai;

/// <summary>MySQL 人工对账与 SQL Server 保持相同的真实 HTTP 和原账本行为。</summary>
[TestClass]
public sealed class AiAgentReconciliationMySqlTests
{
    [TestMethod]
    public async Task Reconciliation_preserves_original_ledger_and_immutable_evidence_async()
    {
        await AiAgentReconciliationAssertions.VerifyAsync(DatabaseProvider.MySql, await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
    }
}
