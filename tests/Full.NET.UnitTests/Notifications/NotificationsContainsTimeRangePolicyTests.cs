using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using NSubstitute;

namespace Full.NET.UnitTests.Notifications;

/// <summary>站内信标题 contains 查询必须使用有界创建时间窗。</summary>
[TestClass]
public sealed class NotificationsContainsTimeRangePolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void Contains_without_dates_uses_the_default_31_day_window()
    {
        var error = CreatePolicy().Validate(null, null, true, out var fromUtc, out var toUtc);
        Assert.IsNull(error);
        Assert.AreEqual(Now, toUtc);
        Assert.AreEqual(Now.AddDays(-NotificationsContainsTimeRangePolicy.MaximumContainsWindowDays), fromUtc);
    }

    [TestMethod]
    public void Contains_rejects_a_partial_window()
    {
        var error = CreatePolicy().Validate(Now.AddDays(-1), null, true, out _, out _);
        Assert.AreEqual(NotificationsErrorCodes.InboxContainsTimeRangeRequired, error!.Code);
        Assert.AreEqual(ErrorType.Validation, error.Type);
    }

    [TestMethod]
    public void Contains_rejects_an_inverted_or_too_wide_window()
    {
        var policy = CreatePolicy();
        Assert.AreEqual(
            NotificationsErrorCodes.InboxTimeRangeInvalid,
            policy.Validate(Now, Now.AddDays(-1), true, out _, out _)!.Code);
        Assert.AreEqual(
            NotificationsErrorCodes.InboxContainsTimeRangeExceeded,
            policy.Validate(Now.AddDays(-32), Now, true, out _, out _)!.Code);
    }

    private static NotificationsContainsTimeRangePolicy CreatePolicy()
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        return new NotificationsContainsTimeRangePolicy(clock);
    }
}
