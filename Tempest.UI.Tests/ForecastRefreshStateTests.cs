using System;
using Tempest.REST;
using Tempest.UI.Services;
using Xunit;

namespace Tempest.UI.Tests;

public sealed class ForecastRefreshStateTests
{
    private static readonly ForecastRefreshSchedule Schedule = new(
        TimeSpan.FromMinutes(360),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromSeconds(600));

    [Fact]
    public void FirstFailure_DoesNotKeepForecast_AndRetriesSoon()
    {
        var state = new ForecastRefreshState();

        state.RecordFailure();

        Assert.False(state.HasForecast);
        Assert.False(state.ShouldKeepDisplayedForecast);
        Assert.Equal(1, state.ConsecutiveFailures);
        Assert.Equal(TimeSpan.FromSeconds(30), state.GetNextDelay(Schedule));
    }

    [Fact]
    public void FailureAfterSuccess_KeepsLastForecast_AndUsesBackoff()
    {
        var state = new ForecastRefreshState();
        state.RecordSuccess();

        state.RecordFailure();
        Assert.True(state.ShouldKeepDisplayedForecast);
        Assert.Equal(TimeSpan.FromSeconds(30), state.GetNextDelay(Schedule));

        state.RecordFailure();
        Assert.True(state.ShouldKeepDisplayedForecast);
        Assert.Equal(TimeSpan.FromSeconds(60), state.GetNextDelay(Schedule));
    }

    [Fact]
    public void SuccessAfterFailures_RestoresNormalRefreshInterval()
    {
        var state = new ForecastRefreshState();
        state.RecordFailure();
        state.RecordFailure();

        state.RecordSuccess();

        Assert.True(state.HasForecast);
        Assert.Equal(0, state.ConsecutiveFailures);
        Assert.Equal(TimeSpan.FromMinutes(360), state.GetNextDelay(Schedule));
    }
}
