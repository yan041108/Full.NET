using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.UnitTests.Growth;

[TestClass]
public sealed class RewardRecoveryTests
{
    private readonly GrowthReward reward = new(Guid.CreateVersion7(), "education", Guid.CreateVersion7(),
        Guid.CreateVersion7(), Guid.CreateVersion7(), 1, 20261230, 3, "Checkin");
    private readonly DateTimeOffset now = DateTimeOffset.UnixEpoch.AddDays(2);

    private GrowthReceipt Receipt(string status) => new(reward.TenantId, reward.ProductCode, reward.ProgramId,
        reward.UserId, reward.RewardId, Guid.CreateVersion7(), reward.Amount, status, reward.TaskCode);

    [TestMethod]
    public void Only_missing_submissions_can_retry_after_five_minutes()
    {
        var row = new RewardState(reward, "Submitted", null, now.AddMinutes(-5));
        var missing = new GrowthLookup(false, null);
        Assert.AreEqual("Waiting", RewardRecovery.Decide(row, missing, null, now.AddTicks(-1)));
        Assert.AreEqual("Retry", RewardRecovery.Decide(row, missing, null, now));
        Assert.AreEqual("Waiting", RewardRecovery.Decide(row, missing, new(1, "Retry", reward.UserId, now), now));
        Assert.AreEqual("Conflict", RewardRecovery.Decide(row, new(true, null), null, now));
        Assert.AreEqual("Conflict", RewardRecovery.Decide(row with { Status = "Pending", GrantId = Guid.CreateVersion7() }, missing, null, now));
    }

    [TestMethod]
    public void Lookup_cannot_change_the_owner_or_grant_or_regress_final_states()
    {
        var approved = Receipt("Approved");
        var row = new RewardState(reward, "Pending", approved.GrantId, now);
        Assert.AreEqual("Sync", RewardRecovery.Decide(row, new(false, approved), null, now));
        foreach (var other in new[] { approved with { UserId = Guid.CreateVersion7() }, approved with { Amount = 4 },
            approved with { ProductCode = "other" }, approved with { TenantId = Guid.CreateVersion7() },
            approved with { TaskCode = "Login" }, approved with { GrantId = Guid.CreateVersion7() },
            approved with { Status = "NoBudget" }, approved with { ProgramId = Guid.CreateVersion7() } })
            Assert.AreEqual("Conflict", RewardRecovery.Decide(row, new(false, other), null, now));
        var settled = row with { Status = "Approved" };
        Assert.AreEqual("Aligned", RewardRecovery.Decide(settled, new(false, approved), null, now));
        Assert.AreEqual("Conflict", RewardRecovery.Decide(settled, new(false, approved with { Status = "Rejected" }), null, now));
        Assert.AreEqual(ReceiptTransition.Ignore, settled.Transition(approved with { Status = "Pending" }));
    }
}
