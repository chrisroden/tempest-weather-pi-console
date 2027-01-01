using System;
using Microsoft.Extensions.Configuration;

namespace Tempest.REST;

/// <summary>
/// Shared forecast refresh timing: normal interval after success, exponential backoff after failure.
/// </summary>
public sealed class ForecastRefreshSchedule
{
    public const int DefaultRefreshMinutes = 360;
    public const int MinimumRefreshMinutes = 15;
    public const int DefaultRetryInitialSeconds = 30;
    public const int DefaultRetryMaxSeconds = 600;

    public ForecastRefreshSchedule(TimeSpan refreshInterval, TimeSpan retryInitialDelay, TimeSpan retryMaxDelay)
    {
        RefreshInterval = refreshInterval;
        RetryInitialDelay = retryInitialDelay;
        RetryMaxDelay = retryMaxDelay < retryInitialDelay ? retryInitialDelay : retryMaxDelay;
    }

    public TimeSpan RefreshInterval { get; }

    public TimeSpan RetryInitialDelay { get; }

    public TimeSpan RetryMaxDelay { get; }

    /// <summary>
    /// Reads forecast timing from configuration, applying the same defaults used by the UI and backend.
    /// </summary>
    public static ForecastRefreshSchedule FromConfiguration(IConfiguration configuration)
    {
        var refreshMinutes = Math.Max(MinimumRefreshMinutes, configuration.GetValue<int?>("ForecastRefreshMinutes") ?? DefaultRefreshMinutes);
        var retryInitialSeconds = Math.Max(1, configuration.GetValue<int?>("ForecastRetryInitialSeconds") ?? DefaultRetryInitialSeconds);
        var retryMaxSeconds = Math.Max(retryInitialSeconds, configuration.GetValue<int?>("ForecastRetryMaxSeconds") ?? DefaultRetryMaxSeconds);

        return new ForecastRefreshSchedule(
            TimeSpan.FromMinutes(refreshMinutes),
            TimeSpan.FromSeconds(retryInitialSeconds),
            TimeSpan.FromSeconds(retryMaxSeconds));
    }

    /// <summary>
    /// Returns the wait before the next fetch. Zero consecutive failures uses the normal refresh interval.
    /// After failures the delay doubles from <see cref="RetryInitialDelay"/> up to <see cref="RetryMaxDelay"/>.
    /// </summary>
    public TimeSpan GetNextDelay(int consecutiveFailures)
    {
        if (consecutiveFailures <= 0)
        {
            return RefreshInterval;
        }

        var multiplier = Math.Pow(2, consecutiveFailures - 1);
        var seconds = RetryInitialDelay.TotalSeconds * multiplier;
        if (double.IsInfinity(seconds) || seconds > RetryMaxDelay.TotalSeconds)
        {
            return RetryMaxDelay;
        }

        return TimeSpan.FromSeconds(seconds);
    }
}
