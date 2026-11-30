using System.Text.Json;
using Notch.Core;
using Xunit;

namespace Notch.Core.Tests;
public class UsageTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
    private static UsageSnapshot Snapshot(double percent, DateTimeOffset? reset = null, string account = "a", int minute = 0) => new(account, "Account", [new("codex/primary", "Codex", "5-hour", percent, 300, reset ?? Now.AddHours(3))], new(null, null, null), Now.AddMinutes(minute), "Connected", true);
    [Theory]
    [InlineData(74, 0, false)] [InlineData(75, 1, false)] [InlineData(89, 1, false)] [InlineData(90, 1, true)] [InlineData(98, 1, true)]
    public void ThresholdsUseHighestCrossedSeverity(double used, int count, bool critical)
    {
        var states = new Dictionary<string, WarningState>(); var result = new UsageWarningEvaluator().Evaluate(Snapshot(used), states, Now);
        Assert.Equal(count, result.Count); if (count > 0) Assert.Equal(critical, result[0].Critical);
        Assert.Empty(new UsageWarningEvaluator().Evaluate(Snapshot(used, minute: 1), states, Now.AddMinutes(1)));
    }
    [Fact] public void SeventyFiveThenNinetyAlertsOnceEach()
    {
        var states = new Dictionary<string, WarningState>(); var rule = new UsageWarningEvaluator();
        Assert.False(Assert.Single(rule.Evaluate(Snapshot(75), states, Now)).Critical);
        Assert.True(Assert.Single(rule.Evaluate(Snapshot(90, minute: 1), states, Now.AddMinutes(1))).Critical);
    }
    [Fact] public void PersistedStateSurvivesRestartAndResetCorrections()
    {
        var states = new Dictionary<string, WarningState>(); var rule = new UsageWarningEvaluator();
        rule.Evaluate(Snapshot(91), states, Now);
        var restored = JsonSerializer.Deserialize<Dictionary<string, WarningState>>(JsonSerializer.Serialize(states))!;
        Assert.Empty(rule.Evaluate(Snapshot(92, Now.AddHours(4), minute: 1), restored, Now.AddMinutes(1)));
        Assert.Empty(rule.Evaluate(Snapshot(1, Now.AddHours(5), minute: 2), restored, Now.AddMinutes(2)));
        Assert.Empty(rule.Evaluate(Snapshot(95, Now.AddHours(5), minute: 3), restored, Now.AddMinutes(3)));
    }
    [Fact] public void OnlyFreshProviderCanConfirmNewWindow()
    {
        var states = new Dictionary<string, WarningState>(); var rule = new UsageWarningEvaluator();
        rule.Evaluate(Snapshot(91, Now.AddMinutes(1)), states, Now);
        Assert.Empty(rule.Evaluate(Snapshot(91, Now.AddMinutes(1)), states, Now.AddMinutes(10)));
        Assert.Empty(rule.Evaluate(Snapshot(5, Now.AddHours(5), minute: 10), states, Now.AddMinutes(10)));
        Assert.Single(rule.Evaluate(Snapshot(76, Now.AddHours(5), minute: 11), states, Now.AddMinutes(11)));
    }
    [Fact] public void SuppressionDefersUntilAFreshResponse()
    {
        var states = new Dictionary<string, WarningState>(); var rule = new UsageWarningEvaluator();
        Assert.Empty(rule.Evaluate(Snapshot(95), states, Now, suppressed: true));
        Assert.Empty(rule.Evaluate(Snapshot(95), states, Now.AddMinutes(1)));
        Assert.Single(rule.Evaluate(Snapshot(95, minute: 2), states, Now.AddMinutes(2)));
    }
    [Fact] public void AccountAndQuotaWindowsAreIndependent()
    {
        var states = new Dictionary<string, WarningState>(); var rule = new UsageWarningEvaluator();
        Assert.Single(rule.Evaluate(Snapshot(95), states, Now));
        Assert.Single(rule.Evaluate(Snapshot(95, account: "b"), states, Now));
        var multiple = Snapshot(95, minute: 1) with { Windows = [new("one", "Group", "primary", 95, null, null), new("two", "Other", "secondary", 78, null, null)] };
        Assert.Equal(2, rule.Evaluate(multiple, states, Now.AddMinutes(1)).Count);
    }
    [Theory] [InlineData(0,90)] [InlineData(90,75)] [InlineData(75,100)]
    public void RejectsInvalidThresholds(double warning, double critical) => Assert.Throws<ArgumentOutOfRangeException>(() => new UsageWarningEvaluator().Evaluate(Snapshot(80), new Dictionary<string, WarningState>(), Now, warning, critical));
    [Fact] public void MissingAndMalformedMetricsAreNotZero()
    {
        using var doc = JsonDocument.Parse("""{"rateLimitsByLimitId":{"test":{"primary":{"usedPercent":85,"resetsAt":null},"secondary":{"usedPercent":-3}}}}""");
        var quota = Assert.Single(UsageParser.ParseLimits(doc.RootElement)); Assert.Null(quota.ResetsUtc); Assert.Null(quota.DurationMinutes); Assert.Equal("Reset time unavailable", quota.ResetText(Now));
        using var missing = JsonDocument.Parse("""{"summary":{"lifetimeTokens":null},"dailyUsageBuckets":null}""");
        var tokens = UsageParser.ParseTokens(missing.RootElement, Now); Assert.Null(tokens.Lifetime); Assert.Null(tokens.Latest); Assert.Null(tokens.SevenDayTotal);
    }
    [Fact] public void DateOnlyBucketsKeepProviderDatesAndRequireSevenDays()
    {
        var days = Enumerable.Range(0,7).Select(i => new DailyTokens(new DateOnly(2026,11,6).AddDays(-i), i+1)).ToArray();
        var tokens = new TokenActivity(days, 100, Now); Assert.Equal(28, tokens.SevenDayTotal); Assert.Equal(new DateOnly(2026,11,6), tokens.Latest!.Date);
        Assert.Null((tokens with { Days = days[..6] }).SevenDayTotal);
    }
    [Fact] public void CountdownDoesNotReplenishOrInventReset()
    {
        var quota = new QuotaWindow("k", "g", "label", 90, null, Now.AddSeconds(-1));
        Assert.Contains("awaiting provider", quota.ResetText(Now)); Assert.Equal(10, quota.RemainingPercent);
    }
}
