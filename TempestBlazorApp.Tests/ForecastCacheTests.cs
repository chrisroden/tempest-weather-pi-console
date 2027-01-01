using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Tempest.REST.Models;
using TempestBlazorApp.Services;
using Xunit;

namespace TempestBlazorApp.Tests;

public sealed class ForecastCacheTests
{
    [Fact]
    public async Task FailedRefresh_KeepsLastGoodForecast()
    {
        var fetches = 0;
        var first = CreateForecast("First");
        var sawFailure = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var cache = CreateCache(
            () =>
            {
                var attempt = Interlocked.Increment(ref fetches);
                if (attempt == 1)
                {
                    return Task.FromResult(first);
                }

                sawFailure.TrySetResult();
                throw new InvalidOperationException("Resource temporarily unavailable");
            },
            new List<TimeSpan>());

        await cache.StartAsync(CancellationToken.None);
        await sawFailure.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(50);
        await cache.StopAsync(CancellationToken.None);

        var snapshot = cache.GetSnapshot();
        Assert.Equal("First", snapshot.Forecast?.LocationName);
        Assert.NotNull(snapshot.LastUpdatedUtc);
        Assert.True(fetches >= 2);
    }

    [Fact]
    public async Task StartupFailure_RetriesWithBackoffThenRestoresRefreshInterval()
    {
        var fetches = 0;
        var delays = new List<TimeSpan>();
        var recovered = CreateForecast("Recovered");
        var recoveredAndScheduled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var cache = CreateCache(
            () =>
            {
                var attempt = Interlocked.Increment(ref fetches);
                if (attempt < 3)
                {
                    throw new InvalidOperationException("Resource temporarily unavailable (swd.weatherflow.com:443)");
                }

                return Task.FromResult(recovered);
            },
            delays,
            onDelay: recorded =>
            {
                if (recorded.Count >= 3)
                {
                    recoveredAndScheduled.TrySetResult();
                }
            });

        await cache.StartAsync(CancellationToken.None);
        await recoveredAndScheduled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cache.StopAsync(CancellationToken.None);

        Assert.True(fetches >= 3);
        Assert.Equal("Recovered", cache.GetSnapshot().Forecast?.LocationName);
        Assert.Equal(TimeSpan.FromSeconds(30), delays[0]);
        Assert.Equal(TimeSpan.FromSeconds(60), delays[1]);
        Assert.Equal(TimeSpan.FromMinutes(360), delays[2]);
    }

    private static ForecastCache CreateCache(
        Func<Task<ForecastResponse>> fetchForecast,
        List<TimeSpan> delays,
        Action<List<TimeSpan>>? onDelay = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ForecastRefreshMinutes"] = "360",
                ["ForecastRetryInitialSeconds"] = "30",
                ["ForecastRetryMaxSeconds"] = "600"
            })
            .Build();

        return new ForecastCache(
            fetchForecast,
            configuration,
            NullLogger<ForecastCache>.Instance,
            (delay, _) =>
            {
                lock (delays)
                {
                    delays.Add(delay);
                    onDelay?.Invoke(delays);
                }

                return Task.CompletedTask;
            });
    }

    private static ForecastResponse CreateForecast(string locationName)
    {
        return new ForecastResponse
        {
            LocationName = locationName,
            CurrentConditions = new CurrentConditions { Conditions = "Clear", Icon = "clear-day" }
        };
    }
}
