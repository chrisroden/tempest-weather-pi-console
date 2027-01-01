using System;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Tempest.REST;
using Xunit;

namespace TempestBlazorApp.Tests;

public sealed class ForecastRefreshScheduleTests
{
    [Fact]
    public void FromConfiguration_UsesDefaultsWhenOmitted()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

        var schedule = ForecastRefreshSchedule.FromConfiguration(configuration);

        Assert.Equal(TimeSpan.FromMinutes(360), schedule.RefreshInterval);
        Assert.Equal(TimeSpan.FromSeconds(30), schedule.RetryInitialDelay);
        Assert.Equal(TimeSpan.FromSeconds(600), schedule.RetryMaxDelay);
    }

    [Fact]
    public void FromConfiguration_ClampsRefreshAndRetryBounds()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ForecastRefreshMinutes"] = "5",
                ["ForecastRetryInitialSeconds"] = "0",
                ["ForecastRetryMaxSeconds"] = "0"
            })
            .Build();

        var schedule = ForecastRefreshSchedule.FromConfiguration(configuration);

        Assert.Equal(TimeSpan.FromMinutes(15), schedule.RefreshInterval);
        Assert.Equal(TimeSpan.FromSeconds(1), schedule.RetryInitialDelay);
        Assert.Equal(TimeSpan.FromSeconds(1), schedule.RetryMaxDelay);
    }

    [Theory]
    [InlineData(0, 360 * 60)]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    [InlineData(4, 240)]
    [InlineData(5, 480)]
    [InlineData(6, 600)]
    [InlineData(12, 600)]
    public void GetNextDelay_UsesRefreshIntervalOrCappedBackoff(int consecutiveFailures, int expectedSeconds)
    {
        var schedule = new ForecastRefreshSchedule(
            TimeSpan.FromMinutes(360),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(600));

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), schedule.GetNextDelay(consecutiveFailures));
    }
}
