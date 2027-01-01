using System;
using Tempest.REST;

namespace Tempest.UI.Services;

/// <summary>
/// Tracks whether the UI has a forecast to keep on screen and how long to wait before the next fetch.
/// </summary>
public sealed class ForecastRefreshState
{
    public bool HasForecast { get; private set; }

    public int ConsecutiveFailures { get; private set; }

    /// <summary>
    /// When a refresh fails after a successful load, keep the last forecast instead of blanking the UI.
    /// </summary>
    public bool ShouldKeepDisplayedForecast => HasForecast;

    public void RecordSuccess()
    {
        HasForecast = true;
        ConsecutiveFailures = 0;
    }

    public void RecordFailure()
    {
        ConsecutiveFailures++;
    }

    public TimeSpan GetNextDelay(ForecastRefreshSchedule schedule)
    {
        return schedule.GetNextDelay(ConsecutiveFailures);
    }
}
